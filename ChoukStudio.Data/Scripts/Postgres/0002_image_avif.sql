-- 0002 — AVIF variants (optimisation, 2026-11-29).
-- Images imported from now on get AVIF files next to WebP and JPEG; older rows keep
-- has_avif = false until "dotnet ChoukStudio.Web.dll backfill-avif" regenerates them
-- from the private masters. The views only offer AVIF when the flag is set.
ALTER TABLE image ADD COLUMN has_avif boolean NOT NULL DEFAULT false;
