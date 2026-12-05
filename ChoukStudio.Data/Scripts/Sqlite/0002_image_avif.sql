-- 0002 — AVIF variants (optimisation, 2026-11-29). Same as the PostgreSQL script.
ALTER TABLE image ADD COLUMN has_avif INTEGER NOT NULL DEFAULT 0;
