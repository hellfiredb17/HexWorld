begin;

create unique index game_sessions_operator_instance_key
    on public.game_sessions (owner_id, world_id, server_name, host, port, transport);

-- The caller cannot supply the owner, status, or heartbeat timestamp.
create function public.register_game_instance(p_instance_id uuid, p_world_id text,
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
           or existing.last_heartbeat <= now() - interval '90 seconds';
    return found;
end;
$$;

create function public.heartbeat_game_instance(p_instance_id uuid, p_current_players integer)
returns boolean language plpgsql security definer set search_path = '' as $$
begin
    update public.game_sessions set last_heartbeat = now(), current_players = p_current_players
        where owner_id = auth.uid() and id = p_instance_id and status in ('open', 'running');
    return found;
end;
$$;

create function public.unregister_game_instance(p_instance_id uuid, p_world_id text,
    p_server_name text, p_host text, p_port integer, p_transport text)
returns boolean language plpgsql security definer set search_path = '' as $$
begin
    delete from public.game_sessions
        where owner_id = auth.uid() and world_id = p_world_id and server_name = p_server_name
          and host = p_host and port = p_port and transport = p_transport
          and (p_instance_id is null or id = p_instance_id);
    return found;
end;
$$;

revoke all on function public.register_game_instance(uuid,text,text,text,integer,text,integer),
    public.heartbeat_game_instance(uuid,integer), public.unregister_game_instance(uuid,text,text,text,integer,text)
    from public, anon, authenticated;
grant execute on function public.register_game_instance(uuid,text,text,text,integer,text,integer),
    public.heartbeat_game_instance(uuid,integer), public.unregister_game_instance(uuid,text,text,text,integer,text)
    to authenticated;

commit;
