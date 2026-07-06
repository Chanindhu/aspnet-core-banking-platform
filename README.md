# ASP.NET Core Banking Platform

A full-stack banking demo built with ASP.NET Core. The repository keeps Assignment 2 Part A and Part B as separate runnable applications inside one professional project structure.

## Project structure

```text
aspnet-core-banking-platform/
├── src/
│   ├── banking-api/        # Part A: standalone REST API + SQLite + seeding
│   └── banking-web-app/    # Part B: data API + business API + MVC web UI
├── docs/
└── postman/
```

## What it includes

- ASP.NET Core REST API for bank account management.
- SQLite database integration with automatic database creation and seeding.
- User profile management with profile information and account links.
- Deposit, withdrawal, transfer, and transaction history workflows.
- MVC web application with user and admin dashboard screens.
- Internal business API layer that proxies requests to the data API.
- Audit logging, basic security checks, and role-style separation for admin/user actions.

## Part A: standalone Banking API

Run from the repository root:

```bash
cd src/banking-api
dotnet restore
dotnet run --project BankWebApi/BankWebApi.csproj
```

Default local URL from launch settings:

```text
http://localhost:5109/swagger
```

## Part B: full banking web app

Part B contains three projects:

```text
BankWebApi       # data API / database layer
BankBusinessApi  # business/proxy API layer
BankWebMvc       # MVC presentation layer
```

Run them in three separate terminals:

```bash
cd src/banking-web-app
dotnet restore
dotnet run --project BankWebApi/BankWebApi.csproj
```

```bash
cd src/banking-web-app
dotnet run --project BankBusinessApi/BankBusinessApi.csproj
```

```bash
cd src/banking-web-app
dotnet run --project BankWebMvc/BankWebMvc.csproj
```

Default local URLs from launch settings:

```text
Data API:      https://localhost:7200/swagger
Business API:  https://localhost:5290/swagger
MVC Web App:   https://localhost:7212
```

If HTTPS certificates are not trusted on Windows, run:

```bash
dotnet dev-certs https --trust
```

## Notes

Generated files are intentionally not committed, including `bin/`, `obj/`, `.vs/`, SQLite database files, and runtime upload folders. The SQLite database is created automatically when the API starts.

## Tech stack

- C#
- ASP.NET Core
- ASP.NET Core MVC
- Entity Framework Core
- SQLite
- Swagger / OpenAPI
- Razor views
