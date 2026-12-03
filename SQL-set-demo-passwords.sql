-- Run this ONCE in the Supabase SQL Editor, after the app has started at least once
-- (the first start creates the tables and seeds these accounts).
--
-- It sets the password of all seeded demo accounts to:  AmrTech123!
-- The value below is the legacy unsalted SHA-256 hash the app still accepts;
-- on the first successful login it is transparently re-hashed with PBKDF2.
--
-- Identifiers are unquoted on purpose: PostgreSQL stores the tables in
-- lowercase (users, passwordhash, email), and quoted "Users" would not match.

UPDATE users
SET passwordhash = '6896338dc7c0ce1710ebf8b571c2c81f282902dccbde65ad27ba9ad6e167dd90'
WHERE LOWER(email) IN (
    'admin@amrtechhub.com',      -- Admin
    'renzo@amrtechhub.com',      -- Staff
    'staff@amrtechhub.com',      -- Staff
    'alex.rivera@example.com',   -- Customer
    'maria.santos@example.com',  -- Customer
    'rider@lokomove.ph',         -- Courier (Lokomove)
    'rider2@lokomove.ph'         -- Courier (Lokomove)
);

-- Verify:
SELECT email, role, left(passwordhash, 12) AS hash_prefix FROM users ORDER BY userid;
