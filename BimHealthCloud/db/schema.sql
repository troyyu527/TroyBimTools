-- BIM Health Cloud's local database (SQLite, node:sqlite). Applied at every start; every statement is idempotent.
-- Times are ISO 8601 UTC text.

-- A model is one file name; each different upload of it is a version.
CREATE TABLE IF NOT EXISTS models (
  id         INTEGER PRIMARY KEY,
  name       TEXT NOT NULL UNIQUE,              -- the uploaded file's name, e.g. "Snowdon Towers Sample Structural.rvt"
  created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS versions (
  id          INTEGER PRIMARY KEY,
  model_id    INTEGER NOT NULL REFERENCES models (id),
  sha256      TEXT NOT NULL,                    -- the same bytes uploaded again reuse the version (no new translation)
  object_key  TEXT NOT NULL,                    -- in the app's OSS bucket
  urn         TEXT NOT NULL,                    -- Model Derivative / Viewer URN
  size        INTEGER NOT NULL,
  translated  INTEGER NOT NULL DEFAULT 0,       -- 1 once the SVF2 translation succeeded
  uploaded_at TEXT NOT NULL,
  UNIQUE (model_id, sha256)
);

-- One run of the pipeline for a version: states in shared/jobState.ts.
CREATE TABLE IF NOT EXISTS jobs (
  id               INTEGER PRIMARY KEY,
  version_id       INTEGER NOT NULL REFERENCES versions (id),
  rule_set         TEXT NOT NULL,
  state            TEXT NOT NULL,
  blocked_from     TEXT,                        -- the state to resume to after "blocked"
  stage_started_at TEXT,                        -- when the current state began (polling back-off, timeouts)
  attempts         INTEGER NOT NULL DEFAULT 0,  -- failed tries of the current stage (transient errors)
  work_item_id     TEXT,
  usage_id         INTEGER,                     -- the usage row of the running work item
  error            TEXT,
  stage_ms         TEXT NOT NULL DEFAULT '{}',  -- JSON: milliseconds per stage (upload, translate, scan, store), N4
  created_at       TEXT NOT NULL,
  updated_at       TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS scans (
  id               INTEGER PRIMARY KEY,
  model_id         INTEGER NOT NULL REFERENCES models (id),
  version_id       INTEGER REFERENCES versions (id),
  job_id           INTEGER REFERENCES jobs (id),
  source           TEXT NOT NULL CHECK (source IN ('cloud', 'desktop')),
  rule_set_name    TEXT NOT NULL,
  rule_set_version TEXT NOT NULL,
  revit_version    TEXT NOT NULL,
  started_utc      TEXT NOT NULL,
  duration_ms      INTEGER NOT NULL,
  element_count    INTEGER NOT NULL,
  score            REAL NOT NULL,
  critical         INTEGER NOT NULL,
  warning          INTEGER NOT NULL,
  info             INTEGER NOT NULL,
  rule_problems    TEXT NOT NULL,               -- JSON array
  stored_at        TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS issues (
  scan_id           INTEGER NOT NULL REFERENCES scans (id),
  rule_id           TEXT NOT NULL,
  kind              TEXT NOT NULL,
  severity          TEXT NOT NULL,
  element_id        INTEGER NOT NULL,
  unique_id         TEXT NOT NULL,
  category          TEXT NOT NULL,
  family_name       TEXT,
  type_name         TEXT,
  level_name        TEXT,
  type_id           INTEGER,
  parameter_name    TEXT,
  parameter_key     TEXT,
  is_type_parameter INTEGER NOT NULL,
  value             TEXT,
  message           TEXT NOT NULL,
  detail            TEXT
);
CREATE INDEX IF NOT EXISTS issues_by_scan ON issues (scan_id);

-- Every paid APS call (F9): written before the call with an estimate, corrected afterwards for work items.
CREATE TABLE IF NOT EXISTS usage (
  id        INTEGER PRIMARY KEY,
  at        TEXT NOT NULL,
  api       TEXT NOT NULL CHECK (api IN ('modelDerivative', 'automation')),
  job_id    INTEGER REFERENCES jobs (id),
  units     REAL NOT NULL,                      -- jobs (Model Derivative) or processing minutes (Automation)
  estimated INTEGER NOT NULL,                   -- 1 while `units` is still the estimate
  reference TEXT                                -- URN or work item id
);
CREATE INDEX IF NOT EXISTS usage_by_time ON usage (at);

-- Rule sets the user uploaded (Step 5); "Default" is the Health Checker's own file and isn't stored here.
CREATE TABLE IF NOT EXISTS rule_sets (
  id          INTEGER PRIMARY KEY,
  name        TEXT NOT NULL UNIQUE COLLATE NOCASE, -- what the user picks: the file's "name", else its file name
  version     TEXT NOT NULL,
  rule_count  INTEGER NOT NULL,
  content     TEXT NOT NULL,                       -- the file as uploaded (comments kept): what Design Automation gets
  uploaded_at TEXT NOT NULL
);
