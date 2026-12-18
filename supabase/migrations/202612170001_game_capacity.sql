begin;

create function public.game_directory_expiry() returns interval
language sql stable set search_path = '' as $$ select interval '90 seconds' $$;

-- Only the server can publish occupancy. Never return player identities to directory clients.
create table public.game_occupancy (
    instance_id uuid primary key references public.game_sessions(id) on delete cascade,
    accounts uuid[] not null
);
alter table public.game_occupancy enable row level security;
revoke all on public.game_occupancy from public, anon, authenticated;

create function public.clear_game_occupancy() returns trigger
language plpgsql security definer set search_path = '' as $$
begin
    delete from public.game_occupancy where instance_id = old.id;
    return new;
end;
$$;
revoke all on function public.clear_game_occupancy() from public, anon, authenticated;
create trigger clear_replaced_game_occupancy before update of id on public.game_sessions
    for each row when (old.id is distinct from new.id) execute function public.clear_game_occupancy();

create function public.publish_game_capacity(p_instance_id uuid, p_connected integer, p_accounts uuid[])
returns boolean language plpgsql security definer set search_path = '' as $$
begin
    update public.game_sessions set current_players = p_connected, last_heartbeat = now()
    where owner_id = auth.uid() and id = p_instance_id and status in ('open', 'running')
      and cardinality(p_accounts) between p_connected and max_players;
    if not found then
        return false;
    end if;
    insert into public.game_occupancy values (p_instance_id, p_accounts)
        on conflict (instance_id) do update set accounts = excluded.accounts;
    return true;
end;
$$;
revoke all on function public.publish_game_capacity(uuid,integer,uuid[]) from public, anon;
grant execute on function public.publish_game_capacity(uuid,integer,uuid[]) to authenticated;

create or replace function public.list_joinable_games()
returns table (id uuid, server_name text, host text, port integer, transport text)
language sql stable security definer set search_path = '' as $$
    select g.id, g.server_name, g.host, g.port, g.transport
    from public.game_sessions g left join public.game_occupancy o on o.instance_id = g.id
    where g.status in ('open', 'running')
      and g.last_heartbeat > now() - public.game_directory_expiry()
      and (greatest(g.current_players, cardinality(o.accounts)) < g.max_players
           or auth.uid() = any(o.accounts))
$$;

create or replace function public.issue_game_ticket(p_instance_id uuid) returns uuid
language plpgsql security definer set search_path = '' as $$
declare issued uuid;
begin
    delete from public.game_join_tickets where expires_at <= now();
    insert into public.game_join_tickets(instance_id, player_id)
    select g.id, auth.uid() from public.list_joinable_games() g where g.id = p_instance_id
    returning ticket into issued;
    return issued;
end;
$$;
commit;
