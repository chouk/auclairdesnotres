-- 0003 — Focal points (home mosaic, 2026-12-11).
-- "x,y,s,score;..." normalized to the image (0..1), strongest first, computed by
-- ImageProcessing.focalPoints. NULL = not computed yet: the FocalBackfillService fills
-- older rows from their private master at startup; '' = computed, nothing found.
ALTER TABLE image ADD COLUMN focal_points text;
