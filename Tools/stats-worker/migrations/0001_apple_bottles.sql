-- Sign in with Apple on Android (worker.js "bottle"): Apple's answer, held ten minutes until the phone that asked uncorks
-- it. state is SHA-256 of a key only that phone holds; nonce is the one Apple signed into the token. A refresh token is
-- kept with it so the phone can later revoke the sign-in (delete account).
CREATE TABLE IF NOT EXISTS apple_bottles (
  state   TEXT NOT NULL,
  token   TEXT NOT NULL,
  nonce   TEXT NOT NULL,
  given   TEXT,
  refresh TEXT,
  at      INTEGER NOT NULL,
  PRIMARY KEY (state, token)
);
CREATE INDEX IF NOT EXISTS apple_bottles_at ON apple_bottles(at);
