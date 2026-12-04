-- Выполняется администратором только в базе up321.
BEGIN;
DO $$
BEGIN
    IF current_database() <> 'up321' OR current_setting('server_version_num')::int / 10000 <> 18 THEN
        RAISE EXCEPTION 'Выберите PostgreSQL 18 → up321';
    END IF;
END $$;

CREATE SCHEMA IF NOT EXISTS up321_app;
CREATE TABLE IF NOT EXISTS up321_app.users (
    login text PRIMARY KEY,
    role text NOT NULL CHECK (role IN ('teacher', 'head', 'admin')),
    password_salt bytea NOT NULL CHECK (octet_length(password_salt) = 16),
    password_hash bytea NOT NULL CHECK (octet_length(password_hash) = 32)
);
COMMIT;

