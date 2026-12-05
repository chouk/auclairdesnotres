-- 0001_initial_schema.sql — SQLite (local development only)
-- Mirror of Scripts/Postgres/0001_initial_schema.sql. Type mapping:
--   bigint identity -> INTEGER PRIMARY KEY, boolean -> INTEGER 0/1,
--   timestamptz/date/uuid -> TEXT (ISO 8601), now() -> CURRENT_TIMESTAMP.
-- Foreign keys are enforced through "Foreign Keys=True" in the connection string.

CREATE TABLE counter (
    name        TEXT PRIMARY KEY,
    value       INTEGER NOT NULL
);

CREATE TABLE session_category (
    id          INTEGER PRIMARY KEY,
    code        TEXT NOT NULL UNIQUE CHECK (code IN ('family', 'couple', 'portrait')),
    slug_fr     TEXT NOT NULL UNIQUE,
    slug_en     TEXT NOT NULL UNIQUE,
    name_fr     TEXT NOT NULL,
    name_en     TEXT NOT NULL,
    intro_fr    TEXT NOT NULL DEFAULT '',
    intro_en    TEXT NOT NULL DEFAULT '',
    sort_order  INTEGER NOT NULL DEFAULT 0
);

CREATE TABLE image (
    id                INTEGER PRIMARY KEY,
    story_id          INTEGER REFERENCES story (id) ON DELETE CASCADE,
    storage_key       TEXT NOT NULL UNIQUE,
    width             INTEGER NOT NULL CHECK (width > 0),
    height            INTEGER NOT NULL CHECK (height > 0),
    dominant_color    TEXT NOT NULL DEFAULT '#A9A69F',
    blur_data_uri     TEXT,
    variant_widths    TEXT NOT NULL DEFAULT '',
    alt_fr            TEXT NOT NULL DEFAULT '',
    alt_en            TEXT NOT NULL DEFAULT '',
    is_black_white    INTEGER NOT NULL DEFAULT 0,
    sort_order        INTEGER NOT NULL DEFAULT 0,
    created_at        TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE story (
    id                    INTEGER PRIMARY KEY,
    numero                INTEGER UNIQUE,
    category_id           INTEGER NOT NULL REFERENCES session_category (id),
    slug_fr               TEXT NOT NULL UNIQUE,
    slug_en               TEXT NOT NULL UNIQUE,
    title_fr              TEXT NOT NULL,
    title_en              TEXT NOT NULL,
    body_fr               TEXT NOT NULL DEFAULT '',
    body_en               TEXT NOT NULL DEFAULT '',
    location              TEXT NOT NULL DEFAULT '',
    session_date          TEXT,
    client_consent_on     TEXT,
    is_published          INTEGER NOT NULL DEFAULT 0,
    published_at          TEXT,
    is_featured           INTEGER NOT NULL DEFAULT 0,
    sort_order            INTEGER NOT NULL DEFAULT 0,
    cover_image_id        INTEGER REFERENCES image (id) ON DELETE SET NULL,
    meta_title_fr         TEXT,
    meta_title_en         TEXT,
    meta_description_fr   TEXT,
    meta_description_en   TEXT,
    created_at            TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at            TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE INDEX ix_story_category_published ON story (category_id, is_published, sort_order);
CREATE INDEX ix_image_story ON image (story_id, sort_order);

CREATE TABLE testimonial (
    id                INTEGER PRIMARY KEY,
    author_name       TEXT NOT NULL,
    category_id       INTEGER REFERENCES session_category (id),
    quote_fr          TEXT NOT NULL,
    quote_en          TEXT NOT NULL,
    photo_image_id    INTEGER REFERENCES image (id) ON DELETE SET NULL,
    client_consent_on TEXT,
    is_published      INTEGER NOT NULL DEFAULT 0,
    sort_order        INTEGER NOT NULL DEFAULT 0,
    created_at        TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE price_package (
    id                INTEGER PRIMARY KEY,
    category_id       INTEGER NOT NULL UNIQUE REFERENCES session_category (id),
    price_from_cents  INTEGER NOT NULL CHECK (price_from_cents >= 0),
    currency          TEXT NOT NULL DEFAULT 'CAD',
    duration_minutes  INTEGER,
    image_count       INTEGER,
    delivery_days     INTEGER,
    inclusions_fr     TEXT NOT NULL DEFAULT '',
    inclusions_en     TEXT NOT NULL DEFAULT '',
    is_active         INTEGER NOT NULL DEFAULT 1,
    updated_at        TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE booking_request (
    id                      INTEGER PRIMARY KEY,
    public_ref              TEXT NOT NULL UNIQUE,
    received_at             TEXT NOT NULL,
    full_name               TEXT NOT NULL,
    email                   TEXT NOT NULL,
    phone                   TEXT,
    session_type            TEXT NOT NULL CHECK (session_type IN ('family', 'couple', 'portrait', 'other')),
    people_count            TEXT,
    preferred_period        TEXT NOT NULL,
    preferred_moment        TEXT CHECK (preferred_moment IN ('weekday_evening', 'weekend', 'any')),
    location_type           TEXT CHECK (location_type IN ('outdoor', 'home', 'unknown')),
    location_detail         TEXT,
    budget_range            TEXT,
    source                  TEXT,
    message                 TEXT NOT NULL,
    lang                    TEXT NOT NULL CHECK (lang IN ('fr', 'en')),
    consent_at              TEXT NOT NULL,
    consent_policy_version  TEXT NOT NULL,
    status                  TEXT NOT NULL DEFAULT 'new'
                            CHECK (status IN ('new', 'in_progress', 'confirmed', 'declined', 'archived')),
    internal_notes          TEXT NOT NULL DEFAULT '',
    status_changed_at       TEXT NOT NULL,
    updated_at              TEXT NOT NULL,
    anonymized_at           TEXT
);

CREATE INDEX ix_booking_request_status ON booking_request (status, received_at DESC);

CREATE TABLE admin_user (
    id                    INTEGER PRIMARY KEY,
    email                 TEXT NOT NULL UNIQUE,
    password_hash         TEXT NOT NULL,
    failed_login_count    INTEGER NOT NULL DEFAULT 0,
    lockout_until         TEXT,
    last_login_at         TEXT,
    created_at            TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
);

CREATE TABLE site_setting (
    key     TEXT PRIMARY KEY,
    value   TEXT NOT NULL
);

INSERT INTO counter (name, value) VALUES ('story_numero', 0);

INSERT INTO session_category (code, slug_fr, slug_en, name_fr, name_en, sort_order) VALUES
    ('family',   'famille',             'family',            'Famille',             'Family',            1),
    ('couple',   'couple',              'couple',            'Couple',              'Couple',            2),
    ('portrait', 'portrait-artistique', 'artistic-portrait', 'Portrait artistique', 'Artistic portrait', 3);

INSERT INTO site_setting (key, value) VALUES
    ('privacy_policy_version', '2026-11-27'),
    ('response_delay_hours', '48');
