# API Endpoint Notes

## Part A: Banking API

Common endpoints include:

```text
POST   /api/accounts
GET    /api/accounts/{accountNumber}
PUT    /api/accounts/{accountNumber}
DELETE /api/accounts/{accountNumber}

POST   /api/accounts/{accountNumber}/deposit
POST   /api/accounts/{accountNumber}/withdraw
GET    /api/accounts/{accountNumber}/transactions
GET    /api/accounts/{accountNumber}/balance

POST   /api/users
GET    /api/users
GET    /api/users/{id}
GET    /api/users/by-email
PUT    /api/users/{id}
DELETE /api/users/{id}
GET    /api/users/{id}/accounts
```

## Part B: Application stack

Part B adds the MVC interface and extended data/business endpoints for:

- user authentication
- user dashboard data
- admin dashboard data
- account status changes
- password changes/resets
- profile photo uploads
- audit log queries
- transaction filtering and transfer workflows

Use the Swagger pages for exact request/response details after running the APIs locally.
