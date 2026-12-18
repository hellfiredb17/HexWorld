begin;

create table public.game_directory_settings (
    singleton boolean primary key default true check (singleton),
    expiry_seconds integer not null default 90 check (expiry_seconds between 90 and 604800)
);
alter table public.game_directory_settings enable row level security;
revoke all on public.game_directory_settings from public, anon, authenticated;
insert into public.game_directory_settings default values;

-- Keep expiry longer than the slowest host heartbeat, ideally at least three intervals.
create or replace function public.game_directory_expiry() returns interval
language sql stable security definer set search_path = '' as $$
    select make_interval(secs => coalesce(
        (select expiry_seconds from public.game_directory_settings where singleton), 90))
$$;
revoke all on function public.game_directory_expiry() from public, anon;
grant execute on function public.game_directory_expiry() to authenticated;

create or replace view public.running_operator_instances with (security_invoker = true) as
    select id, world_id, server_name, host, port, transport, current_players, max_players
    from public.game_sessions
    where status in ('open', 'running')
      and last_heartbeat > now() - public.game_directory_expiry();

create or replace function public.register_game_instance(p_instance_id uuid, p_world_id text,
    p_server_name text, p_host text, p_port integer, p_transport text, p_max_players integer)
returns boolean language plpgsql security definer set search_path = '' as $$
begin
    insert into public.game_sessions as existing
        (id, owner_id, world_id, server_name, host, port, transport, max_players, status)
    values (p_instance_id, auth.uid(), p_world_id, p_server_name, p_host, p_port,
            p_transport, p_max_players, 'open')
    on conflict (owner_id, world_id, server_name, host, port, transport) do update
        set id = excluded.id, status = 'open', max_players = excluded.max_players,
            current_players = case when existing.id = excluded.id then existing.current_players else 0 end,
            last_heartbeat = now()
        where existing.id = excluded.id or existing.status = 'closed'
           or existing.last_heartbeat <= now() - public.game_directory_expiry();
    return found;
end;
$$;

create or replace function public.consume_game_ticket(p_instance_id uuid, p_ticket uuid) returns uuid
language sql security definer set search_path = '' as $$
    delete from public.game_join_tickets t using public.game_sessions g
    where t.ticket = p_ticket and t.instance_id = p_instance_id and t.expires_at > now()
        and g.id = t.instance_id and g.owner_id = auth.uid() and g.status in ('open', 'running')
        and g.last_heartbeat > now() - public.game_directory_expiry()
    returning t.player_id
$$;

commit;
