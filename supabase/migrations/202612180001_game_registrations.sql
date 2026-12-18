begin;

-- A live directory row can be deleted during recovery. Keep the roster under the stable
-- owner/game identity independently, including when another owner reuses an instance ID.
create table public.game_registrations (
    owner_id uuid not null references auth.users(id) on delete cascade,
    instance_id uuid not null,
    player_id uuid not null references auth.users(id) on delete cascade,
    registered_at timestamptz,
    primary key (owner_id, instance_id, player_id)
);
alter table public.game_registrations enable row level security;
revoke all on public.game_registrations from public, anon, authenticated;

-- Redemption establishes proof only. A rejected connection never enters the accepted host roster.
create or replace function public.consume_game_ticket(p_instance_id uuid, p_ticket uuid) returns uuid
language plpgsql security definer set search_path = '' as $$
declare
    player uuid;
begin
    delete from public.game_join_tickets t using public.game_sessions g
    where t.ticket = p_ticket and t.instance_id = p_instance_id and t.expires_at > now()
        and g.id = t.instance_id and g.owner_id = auth.uid() and g.status in ('open', 'running')
        and g.last_heartbeat > now() - public.game_directory_expiry()
    returning t.player_id into player;
    if player is not null then
        insert into public.game_registrations(owner_id, instance_id, player_id)
            values(auth.uid(), p_instance_id, player) on conflict do nothing;
    end if;
    return player;
end;
$$;

-- A verified connection counts once the host accepts it, even if waiting for a spawn tile.
create function public.register_game_players(p_instance_id uuid, p_players uuid[]) returns integer
language plpgsql security definer set search_path = '' as $$
declare
    host_id uuid := auth.uid();
begin
    perform 1 from public.game_sessions
        where id = p_instance_id and owner_id = host_id and status in ('open', 'running')
        for key share;
    if not found then
        raise exception 'Game unavailable for this operator' using errcode = '42501';
    end if;
    update public.game_registrations set registered_at = now()
        where owner_id = host_id and instance_id = p_instance_id
          and player_id = any(p_players) and registered_at is null;
    return (select count(*)::integer from public.game_registrations
        where owner_id = host_id and instance_id = p_instance_id and registered_at is not null);
end;
$$;
revoke all on function public.register_game_players(uuid, uuid[]) from public, anon;
grant execute on function public.register_game_players(uuid, uuid[]) to authenticated;

commit;
