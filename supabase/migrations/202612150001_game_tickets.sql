begin;

create table public.game_join_tickets (
    ticket uuid primary key default gen_random_uuid(),
    instance_id uuid not null references public.game_sessions(id) on delete cascade,
    player_id uuid not null references auth.users(id) on delete cascade,
    expires_at timestamptz not null default now() + interval '45 seconds'
);
alter table public.game_join_tickets enable row level security;
revoke all on public.game_join_tickets from public, anon, authenticated;
create index game_join_tickets_expiry on public.game_join_tickets(expires_at);

create function public.invalidate_game_tickets() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
    delete from public.game_join_tickets where instance_id = old.id;
    return new;
end;
$$;
revoke all on function public.invalidate_game_tickets() from public, anon, authenticated;
create trigger expire_replaced_game_tickets before update of id on public.game_sessions
    for each row when (old.id is distinct from new.id) execute function public.invalidate_game_tickets();

create function public.issue_game_ticket(p_instance_id uuid) returns uuid
language plpgsql security definer set search_path = '' as $$
declare issued uuid;
begin
    delete from public.game_join_tickets where expires_at <= now();
    insert into public.game_join_tickets(instance_id, player_id)
    select id, auth.uid() from public.game_sessions
    where id = p_instance_id and status in ('open', 'running')
        and last_heartbeat > now() - interval '90 seconds' and current_players < max_players
    returning ticket into issued;
    return issued;
end;
$$;

create function public.consume_game_ticket(p_instance_id uuid, p_ticket uuid) returns uuid
language sql security definer set search_path = '' as $$
    delete from public.game_join_tickets t using public.game_sessions g
    where t.ticket = p_ticket and t.instance_id = p_instance_id and t.expires_at > now()
        and g.id = t.instance_id and g.owner_id = auth.uid() and g.status in ('open', 'running')
        and g.last_heartbeat > now() - interval '90 seconds'
    returning t.player_id
$$;

revoke all on function public.issue_game_ticket(uuid), public.consume_game_ticket(uuid, uuid) from public, anon;
grant execute on function public.issue_game_ticket(uuid), public.consume_game_ticket(uuid, uuid) to authenticated;
commit;
