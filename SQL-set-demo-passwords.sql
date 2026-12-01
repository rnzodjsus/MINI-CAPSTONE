-- Run this ONCE in the Supabase SQL Editor, after the app has started at least once
-- (the first start creates the tables and seeds these accounts).
--
-- It sets the password of all four seeded demo accounts to:  AmrTech123!
-- The value below is the legacy unsalted SHA-256 hash the app still accepts;
-- on the first successful login it is transparently re-hashed with PBKDF2.

UPDATE "Users"
SET "PasswordHash" = '6896338dc7c0ce1710ebf8b571c2c81f282902dccbde65ad27ba9ad6e167dd90'
WHERE "Email" IN (
    'renzo@amrtechhub.com',      -- Staff
    'staff@amrtechhub.com',      -- Staff
    'alex.rivera@example.com',   -- Customer
    'maria.santos@example.com'   -- Customer
);

-- Verify:
SELECT "Email", "Role", left("PasswordHash", 12) AS hash_prefix FROM "Users" ORDER BY "UserId";
