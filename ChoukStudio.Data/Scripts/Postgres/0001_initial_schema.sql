-- 0001_initial_schema.sql — PostgreSQL (production)
-- Every migration exists in BOTH dialects (Scripts/Postgres and Scripts/Sqlite) with the same file name.
-- Never edit a script once applied: add a new numbered script instead.

-- Monotonic counters (story numbers "N° 07": never reused, even after deletion).
CREATE TABLE counter (
    name        text PRIMARY KEY,
    value       integer NOT NULL
);

CREATE TABLE session_category (
    id          bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    code        text NOT NULL UNIQUE CHECK (code IN ('family', 'couple', 'portrait')),
    slug_fr     text NOT NULL UNIQUE,
    slug_en     text NOT NULL UNIQUE,
    name_fr     text NOT NULL,
    name_en     text NOT NULL,
    intro_fr    text NOT NULL DEFAULT '',
    intro_en    text NOT NULL DEFAULT '',
    sort_order  integer NOT NULL DEFAULT 0
);

CREATE TABLE story (
    id                    bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    numero                integer UNIQUE,                       -- NULL until first publication
    category_id           bigint NOT NULL REFERENCES session_category (id),
    slug_fr               text NOT NULL UNIQUE,
    slug_en               text NOT NULL UNIQUE,
    title_fr              text NOT NULL,
    title_en              text NOT NULL,
    body_fr               text NOT NULL DEFAULT '',
    body_en               text NOT NULL DEFAULT '',
    location              text NOT NULL DEFAULT '',
    session_date          date,
    client_consent_on     date,                                 -- written authorization to publish (children!)
    is_published          boolean NOT NULL DEFAULT false,
    published_at          timestamptz,
    is_featured           boolean NOT NULL DEFAULT false,
    sort_order            integer NOT NULL DEFAULT 0,
    cover_image_id        bigint,                               -- FK added after table image
    meta_title_fr         text,
    meta_title_en         text,
    meta_description_fr   text,
    meta_description_en   text,
    created_at            timestamptz NOT NULL DEFAULT now(),
    updated_at            timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE image (
    id                bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    story_id          bigint REFERENCES story (id) ON DELETE CASCADE,   -- NULL = site image (hero, about, menu…)
    storage_key       text NOT NULL UNIQUE,                     -- random id, never the uploaded file name
    width             integer NOT NULL CHECK (width > 0),
    height            integer NOT NULL CHECK (height > 0),
    dominant_color    char(7) NOT NULL DEFAULT '#A9A69F',       -- '#RRGGBB'
    blur_data_uri     text,                                     -- optional ~20px placeholder
    variant_widths    text NOT NULL DEFAULT '',                 -- e.g. '480,800,1200,1600'
    alt_fr            text NOT NULL DEFAULT '',
    alt_en            text NOT NULL DEFAULT '',
    is_black_white    boolean NOT NULL DEFAULT false,
    sort_order        integer NOT NULL DEFAULT 0,
    created_at        timestamptz NOT NULL DEFAULT now()
);

ALTER TABLE story
    ADD CONSTRAINT fk_story_cover_image FOREIGN KEY (cover_image_id) REFERENCES image (id) ON DELETE SET NULL;

CREATE INDEX ix_story_category_published ON story (category_id, is_published, sort_order);
CREATE INDEX ix_image_story ON image (story_id, sort_order);

CREATE TABLE testimonial (
    id                bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    author_name       text NOT NULL,
    category_id       bigint REFERENCES session_category (id),
    quote_fr          text NOT NULL,
    quote_en          text NOT NULL,
    photo_image_id    bigint REFERENCES image (id) ON DELETE SET NULL,
    client_consent_on date,                                     -- written authorization to publish
    is_published      boolean NOT NULL DEFAULT false,
    sort_order        integer NOT NULL DEFAULT 0,
    created_at        timestamptz NOT NULL DEFAULT now()
);

-- "à partir de" price, one per category (decision Q2, S3).
CREATE TABLE price_package (
    id                bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    category_id       bigint NOT NULL UNIQUE REFERENCES session_category (id),
    price_from_cents  integer NOT NULL CHECK (price_from_cents >= 0),
    currency          char(3) NOT NULL DEFAULT 'CAD',
    duration_minutes  integer,
    image_count       integer,
    delivery_days     integer,
    inclusions_fr     text NOT NULL DEFAULT '',                 -- one inclusion per line
    inclusions_en     text NOT NULL DEFAULT '',
    is_active         boolean NOT NULL DEFAULT true,
    updated_at        timestamptz NOT NULL DEFAULT now()
);

CREATE TABLE booking_request (
    id                      bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    public_ref              uuid NOT NULL UNIQUE,
    received_at             timestamptz NOT NULL,
    full_name               text NOT NULL,
    email                   text NOT NULL,
    phone                   text,
    session_type            text NOT NULL CHECK (session_type IN ('family', 'couple', 'portrait', 'other')),
    people_count            text,
    preferred_period        text NOT NULL,
    preferred_moment        text CHECK (preferred_moment IN ('weekday_evening', 'weekend', 'any')),
    location_type           text CHECK (location_type IN ('outdoor', 'home', 'unknown')),
    location_detail         text,
    budget_range            text,
    source                  text,
    message                 text NOT NULL,
    lang                    char(2) NOT NULL CHECK (lang IN ('fr', 'en')),
    consent_at              timestamptz NOT NULL,               -- Loi 25: proof of consent
    consent_policy_version  text NOT NULL,
    status                  text NOT NULL DEFAULT 'new'
                            CHECK (status IN ('new', 'in_progress', 'confirmed', 'declined', 'archived')),
    internal_notes          text NOT NULL DEFAULT '',
    status_changed_at       timestamptz NOT NULL,
    updated_at              timestamptz NOT NULL,
    anonymized_at           timestamptz                         -- set by the retention job
);

CREATE INDEX ix_booking_request_status ON booking_request (status, received_at DESC);

CREATE TABLE admin_user (
    id                    bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    email                 text NOT NULL UNIQUE,
    password_hash         text NOT NULL,                        -- ASP.NET Core PasswordHasher (PBKDF2)
    failed_login_count    integer NOT NULL DEFAULT 0,
    lockout_until         timestamptz,
    last_login_at         timestamptz,
    created_at            timestamptz NOT NULL DEFAULT now()
);

-- Small key/value store for site-wide settings (hero image ids, Instagram URL…).
CREATE TABLE site_setting (
    key     text PRIMARY KEY,
    value   text NOT NULL
);

-- Seed data ------------------------------------------------------------------

INSERT INTO counter (name, value) VALUES ('story_numero', 0);

INSERT INTO session_category (code, slug_fr, slug_en, name_fr, name_en, sort_order) VALUES
    ('family',   'famille',             'family',            'Famille',             'Family',            1),
    ('couple',   'couple',              'couple',            'Couple',              'Couple',            2),
    ('portrait', 'portrait-artistique', 'artistic-portrait', 'Portrait artistique', 'Artistic portrait', 3);

INSERT INTO site_setting (key, value) VALUES
    ('privacy_policy_version', '2026-11-27'),
    ('response_delay_hours', '48');
