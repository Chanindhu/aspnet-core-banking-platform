# Architecture Notes

## Repository approach

This repository intentionally keeps Part A and Part B as separate runnable folders. They are not merged into one codebase because they were designed as two related deliverables.

- `src/banking-api` is the standalone Part A banking REST API.
- `src/banking-web-app` is the Part B application stack with a data API, business API, and MVC UI.

This keeps the project easy to run while still presenting it as one complete banking platform.

## Part A

The Part A service provides the backend banking API. It uses Entity Framework Core with SQLite and includes account, transaction, and user profile functionality. The database is created at startup and seeded with demo data when empty.

## Part B

The Part B app expands the backend into a two-layer web application:

- Data API: handles persistence, banking operations, users, accounts, transactions, and audit logs.
- Business API: acts as a controlled API layer/proxy between the UI and backend service.
- MVC Web UI: provides user-facing and admin-facing dashboard pages.

## Runtime data

SQLite database files and uploaded profile images are runtime-generated and are ignored by Git. Empty `.gitkeep` files are included only so the expected folders exist after cloning.
