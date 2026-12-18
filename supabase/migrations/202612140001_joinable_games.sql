begin;

create function public.list_joinable_games()
returns table (id uuid, server_name text, host text, port integer, transport text)
language sql stable security definer set search_path = '' as $$
    select g.id, g.server_name, g.host, g.port, g.transport
    from public.game_sessions g
    where g.status in ('open', 'running')
      and g.last_heartbeat > now() - interval '90 seconds'
      and g.current_players < g.max_players
$$;

revoke all on function public.list_joinable_games() from public;
grant execute on function public.list_joinable_games() to anon, authenticated;

commit;
