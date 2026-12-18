begin;

-- Administrators can edit lifetime_seconds in the Supabase table editor.
-- Only tickets issued after the change use the new lifetime.
create table public.game_ticket_settings (
    singleton boolean primary key default true check (singleton),
    lifetime_seconds integer not null default 45 check (lifetime_seconds > 0)
);
alter table public.game_ticket_settings enable row level security;
revoke all on public.game_ticket_settings from public, anon, authenticated;
insert into public.game_ticket_settings default values;

create function public.game_ticket_expiration() returns timestamptz
language sql stable set search_path = '' as $$
    select now() + make_interval(secs => coalesce(
        (select lifetime_seconds from public.game_ticket_settings where singleton), 45))
$$;
revoke all on function public.game_ticket_expiration() from public, anon, authenticated;

alter table public.game_join_tickets
    alter column expires_at set default public.game_ticket_expiration();

commit;
