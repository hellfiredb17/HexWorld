begin;

create table public.game_sessions (
    id uuid primary key default gen_random_uuid(),
    owner_id uuid not null references auth.users(id),
    world_id text not null,
    server_name text not null,
    host text not null,
    port integer not null check (port between 1 and 65535),
    transport text not null check (transport in ('tcp', 'udp')),
    status text not null check (status in ('starting', 'open', 'running', 'draining', 'closed')),
    current_players integer not null default 0,
    max_players integer not null check (max_players > 0),
    last_heartbeat timestamptz not null default now(),
    check (current_players between 0 and max_players)
);

create index game_sessions_owner_heartbeat_idx on public.game_sessions (owner_id, last_heartbeat);
alter table public.game_sessions enable row level security;
revoke all on public.game_sessions from public, anon, authenticated;
grant select on public.game_sessions to authenticated;
create policy operator_reads_own_instances on public.game_sessions
    for select to authenticated using (owner_id = (select auth.uid()));

-- Use database time. Full worlds still belong in the operator's management list.
create view public.running_operator_instances with (security_invoker = true) as
    select id, world_id, server_name, host, port, transport, current_players, max_players
    from public.game_sessions
    where status in ('open', 'running')
      and last_heartbeat > now() - interval '90 seconds';

revoke all on public.running_operator_instances from public, anon, authenticated;
grant select on public.running_operator_instances to authenticated;
commit;
