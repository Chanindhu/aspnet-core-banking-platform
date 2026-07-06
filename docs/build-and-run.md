# Build and Run

## Requirements

- .NET SDK 8 or compatible SDK installed
- Visual Studio 2022 or later recommended for Windows

## Build all projects manually

From the root folder:

```bash
dotnet restore src/banking-api/BankWebApi.sln
dotnet build src/banking-api/BankWebApi.sln

dotnet restore src/banking-web-app/BankWebApi.sln
dotnet build src/banking-web-app/BankWebApi.sln
```

## Run Part A

```bash
cd src/banking-api
dotnet run --project BankWebApi/BankWebApi.csproj
```

Open:

```text
http://localhost:5109/swagger
```

## Run Part B

Open three terminals.

Terminal 1:

```bash
cd src/banking-web-app
dotnet run --project BankWebApi/BankWebApi.csproj
```

Terminal 2:

```bash
cd src/banking-web-app
dotnet run --project BankBusinessApi/BankBusinessApi.csproj
```

Terminal 3:

```bash
cd src/banking-web-app
dotnet run --project BankWebMvc/BankWebMvc.csproj
```

Then open:

```text
https://localhost:7212
```

## HTTPS certificate fix

```bash
dotnet dev-certs https --trust
```

## Build check note

This cleaned repository was prepared in an environment without the .NET SDK installed, so the project files were not fully build-tested here. Build once locally before pushing public changes.
