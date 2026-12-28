# Account API for the website

Set `Account.ApiUrl` in `Account.cs` to the https base address. All bodies are JSON.

| Call | Sends | Answers |
|---|---|---|
| POST /register | username, email, password | 200 {username, email, token}, 409 if taken |
| POST /login | username (empty), email, password | 200 {username, email, token}, 401 if wrong |
| GET /me | header `Authorization: Bearer <token>` | 200, or 401 if the token expired |

Server rules: hash passwords (Argon2id or bcrypt), rate-limit sign-in attempts, verify emails, expire tokens.
Accounts made on a PC before the website is connected are not uploaded.
