CREATE TABLE IF NOT EXISTS homes(
    id uuid PRIMARY KEY,
    revision bigint NOT NULL DEFAULT 0 CHECK (revision >= 0),
    changed_at timestamptz NOT NULL DEFAULT now(),
    state jsonb NOT NULL CHECK (jsonb_typeof(state) = 'object' AND (state->>'Revision')::bigint = revision)
);
CREATE TABLE IF NOT EXISTS photos(
    home uuid NOT NULL REFERENCES homes(id) ON DELETE CASCADE,
    id uuid NOT NULL,
    mime text NOT NULL CHECK (mime IN ('image/png','image/jpeg','image/webp')),
    body bytea NOT NULL CHECK (octet_length(body) BETWEEN 9 AND 3000000),
    created_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY(home,id)
);
