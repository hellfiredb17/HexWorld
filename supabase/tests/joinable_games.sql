-- Run against a local Supabase database after applying migrations.
begin;

insert into auth.users (id) values
    ('00000000-0000-4000-8000-000000000001'), ('00000000-0000-4000-8000-000000000002');
insert into public.game_sessions
    (owner_id, world_id, server_name, host, port, transport, status, current_players, max_players, last_heartbeat)
select ('00000000-0000-4000-8000-00000000000' || owner)::uuid, 'fixture', name,
       'fixture.test', port, 'udp', status, players, 2, now() - age
from (values (1, 'fixture-own', 7100, 'open', 0, interval '0 seconds'),
             (2, 'fixture-other', 7101, 'running', 1, interval '89 seconds'),
             (2, 'fixture-closed', 7102, 'closed', 0, interval '0 seconds'),
             (2, 'fixture-full', 7103, 'open', 2, interval '0 seconds'),
             (2, 'fixture-expired', 7104, 'open', 1, interval '90 seconds'))
as fixtures(owner, name, port, status, players, age);

set local role authenticated;
select set_config('request.jwt.claim.sub','00000000-0000-4000-8000-000000000001',true);
do $$
begin
    if (select array_agg(server_name order by server_name) from public.list_joinable_games()
        where host = 'fixture.test') is distinct from array['fixture-other','fixture-own'] then
        raise exception 'Cross-owner discovery or availability filtering failed';
    end if;
    if (select array_agg(server_name) from public.running_operator_instances where host = 'fixture.test')
        is distinct from array['fixture-own'] then
        raise exception 'Owner-only management listing failed';
    end if;
    if (select public.unregister_game_instance(id, 'fixture', server_name, host, port, transport)
        from public.list_joinable_games() where server_name = 'fixture-other' and host = 'fixture.test') then
        raise exception 'An operator unregistered another operator''s game';
    end if;
end $$;

set local role anon;
do $$
begin
    if (select count(*) from public.list_joinable_games() where host = 'fixture.test') <> 2
        or has_table_privilege(current_user, 'public.game_sessions', 'select') then
        raise exception 'Anonymous discovery must expose only the limited read contract';
    end if;
end $$;

rollback;
