-- Initial user table. Same shape as Fast's Alembic revision 001, plus security_stamp (see User.SecurityStamp).
CREATE TABLE IF NOT EXISTS "user" (
    id uuid PRIMARY KEY,
    email varchar(255) NOT NULL,
    is_active boolean NOT NULL,
    is_superuser boolean NOT NULL,
    full_name varchar(255),
    hashed_password varchar NOT NULL,
    security_stamp varchar(64) NOT NULL DEFAULT replace(gen_random_uuid()::text, '-', '')
);

-- A database Fast's Alembic built has the table without the column; each existing row gets its own stamp.
ALTER TABLE "user" ADD COLUMN IF NOT EXISTS security_stamp varchar(64) NOT NULL DEFAULT replace(gen_random_uuid()::text, '-', '');

CREATE UNIQUE INDEX IF NOT EXISTS ix_user_email ON "user" (email);
