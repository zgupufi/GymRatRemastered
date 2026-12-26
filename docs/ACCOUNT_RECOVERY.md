# Account recovery

A user who forgot the password cannot get back in on their own, and a stored password can only be replaced by the owner. Email addresses are not verified in this app, so the owner first makes sure the request really comes from the user, through a channel they already know.

## Reset link (normal way)

1. Make sure the request comes from the user.
2. Run the command inside the running API container. On Railway:

   ```powershell
   railway ssh -- dotnet GymRatService.API.dll create-reset-link <email>
   ```

   The Railway CLI needs an SSH key registered with Railway. Locally, `dotnet run --project backend/src/GymRatService.API -- create-reset-link <email>` does the same against the local database.
3. The command prints one link, valid for 24 hours and for one use. For an email without an account it prints an error and exits with code 1. The web address in the link comes from `Cors:AllowedOrigins:0`.
4. Send the link to the user yourself. The token sits after `#`, so it never reaches a server log.
5. The user opens the link, chooses a new password and logs in. Every old session of that account ends, and any other open reset link of the account stops working.

Never paste a link into a public place. Anybody holding the link can set the password until it is used or expires.

## If the command cannot be used (database console)

A stored password depends only on the password, its salt and the server secret, not on the user. Copying the two columns from a throw-away account therefore gives the user a temporary password.

1. Make sure the request really comes from the user.
2. Take a backup.
3. Register a throw-away account in the app with a long temporary password.
4. In the database console, first check that the select returns exactly 2 rows, then run the rest:

   ```sql
   SELECT "Id", "Email" FROM "Users" WHERE "Email" IN ('<user email>', '<temp email>');

   BEGIN;
   UPDATE "Users" AS target
   SET "PasswordHash" = temp."PasswordHash", "PasswordSalt" = temp."PasswordSalt"
   FROM "Users" AS temp
   WHERE target."Email" = '<user email>' AND temp."Email" = '<temp email>';
   UPDATE "RefreshTokens" SET "RevokedAt" = now()
   WHERE "RevokedAt" IS NULL
     AND "UserId" = (SELECT "Id" FROM "Users" WHERE "Email" = '<user email>');
   COMMIT;
   ```

5. Delete the throw-away account in the app. Send the temporary password to the user and ask them to change it at once in Settings.

Run these statements once on a local PostgreSQL before they are needed in production.

## Contact address on the login page

The login page shows "Forgot your password? Write to ..." only when the web build has `VITE_SUPPORT_EMAIL` set (see `frontend/.env.example`). Use an address you read daily that is not your private one. While it is empty the line is hidden.
