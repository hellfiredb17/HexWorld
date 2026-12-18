-- Run after the game ticket migration in an isolated Supabase database.
begin;
do $$
declare
    host_id uuid := gen_random_uuid();
    player uuid := gen_random_uuid();
    game uuid := gen_random_uuid();
    other uuid := gen_random_uuid();
    proof uuid;
    original_expiration timestamptz;
begin
    insert into auth.users(id) values (host_id), (player);
    insert into public.game_sessions(id, owner_id, world_id, server_name, host, port, transport, status, max_players)
    values (game, host_id, 'world', 'first', 'fixture.test', 7100, 'tcp', 'open', 2),
           (other, host_id, 'world', 'second', 'fixture.test', 7101, 'tcp', 'open', 2);
    if has_function_privilege('anon', 'public.issue_game_ticket(uuid)', 'execute')
        or has_function_privilege('anon', 'public.consume_game_ticket(uuid,uuid)', 'execute')
        or has_table_privilege('authenticated', 'public.game_join_tickets', 'select') then
        raise exception 'Unexpected ticket access';
    end if;
    if has_table_privilege('authenticated', 'public.game_ticket_settings', 'update')
        or has_table_privilege('anon', 'public.game_ticket_settings', 'insert') then
        raise exception 'Players can change the ticket lifetime';
    end if;
    begin
        update public.game_ticket_settings set lifetime_seconds = 0;
        raise exception 'Accepted a zero lifetime';
    exception when check_violation then
        null;
    end;
    update public.game_ticket_settings set lifetime_seconds = default;
    perform set_config('request.jwt.claim.sub', player::text, true);
    proof := public.issue_game_ticket(game);
    select expires_at into strict original_expiration from public.game_join_tickets where ticket = proof;
    update public.game_ticket_settings set lifetime_seconds = 75;
    if original_expiration <> now() + interval '45 seconds'
        or (select expires_at from public.game_join_tickets where ticket = proof) <> original_expiration then
        raise exception 'Changing the lifetime altered an existing ticket';
    end if;
    set local role authenticated;
    perform set_config('request.jwt.claim.sub', player::text, true);
    proof := public.issue_game_ticket(game);
    if proof is null or public.consume_game_ticket(game, proof) is not null then
        raise exception 'Only the game owner can redeem a ticket';
    end if;
    reset role;
    if (select expires_at from public.game_join_tickets where ticket = proof)
        is distinct from now() + interval '75 seconds' then
        raise exception 'New ticket did not use configured lifetime';
    end if;
    set local role authenticated;
    perform set_config('request.jwt.claim.sub', host_id::text, true);
    if public.consume_game_ticket(other, proof) is not null then
        raise exception 'Ticket accepted for another game';
    end if;
    if public.consume_game_ticket(game, proof) is distinct from player then
        raise exception 'Verified identity mismatch';
    end if;
    if public.consume_game_ticket(game, proof) is not null then
        raise exception 'Ticket was reusable';
    end if;
    proof := public.issue_game_ticket(game);
    reset role;
    update public.game_join_tickets set expires_at = now() where ticket = proof;
    if public.consume_game_ticket(game, proof) is not null then
        raise exception 'Expired ticket accepted';
    end if;
    proof := public.issue_game_ticket(game);
    update public.game_sessions set last_heartbeat = now() - interval '91 seconds' where id = game;
    if public.consume_game_ticket(game, proof) is not null or public.issue_game_ticket(game) is not null then
        raise exception 'Expired listing allowed ticket use';
    end if;
    update public.game_sessions set id = gen_random_uuid() where id = game;
    if exists (select from public.game_join_tickets where ticket = proof) then
        raise exception 'A replacement game inherited an outstanding ticket';
    end if;
end;
$$;
rollback;
