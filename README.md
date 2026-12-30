<div align="center">

# 🔐 SharpVault

**An open-source password and secrets manager for organisations, built with C# and .NET.**

Blazor web app · Azure Table Storage · Azure Key Vault · Microsoft Entra ID

[![License: AGPL v3](https://img.shields.io/badge/License-AGPL_v3-blue.svg)](LICENSE)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)
[![Blazor](https://img.shields.io/badge/Blazor-Web-512BD4)](https://dotnet.microsoft.com/apps/aspnet/web-apps/blazor)
[![Aspire](https://img.shields.io/badge/Aspire-Local%20dev-512BD4)](https://learn.microsoft.com/dotnet/aspire/)
[![PRs Welcome](https://img.shields.io/badge/PRs-welcome-brightgreen.svg)](CONTRIBUTING.md)
[![CI](https://github.com/SwartBergStudio/SharpVault/actions/workflows/ci.yml/badge.svg)](https://github.com/SwartBergStudio/SharpVault/actions/workflows/ci.yml)

[![Buy Me A Coffee](https://img.shields.io/badge/Buy%20Me%20A%20Coffee-ffdd00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/swartbergstudio)

</div>

---

> ⚠️ **Status: feature complete, not yet audited.** Everything planned for the web app is built, merged to `main` and covered by automated tests.
>
> The tests run against the Azurite storage emulator and fakes. SharpVault has not yet been run against a real Entra ID tenant, Key Vault or Azure Table Storage, and it has not been independently security-audited. Please don't use it as your only store for important credentials yet. Open items are in [docs/PROGRESS.md](docs/PROGRESS.md).

## ✨ Why SharpVault?

SharpVault is a team password manager for organisations that already run on Microsoft Entra ID and Azure. It is built end to end in **C# and .NET**, so .NET developers can read, audit, extend and self-host every layer.

- **Sign in with your organisation account**: Microsoft Entra ID with app roles for admins and users.
- **Cheap to run**: secrets live in Azure Table Storage, accessed with Entra role-based access (no storage keys).
- **Your keys, your Key Vault**: every secret is encrypted with its own key, wrapped by a key in your Azure Key Vault.
- **Built for staff changes**: when someone leaves, is dismissed or passes away, admins lock them out and transfer their secrets, with a second admin's approval and a full audit trail.
- **Private by default**: each user sees only their own vault and what is shared with them. Admin rights do not unlock anyone else's secrets.
- **Open source**: transparent code you can inspect and trust.

## 🧩 Features

The full specification is in [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md).

### Vault
- Encrypted vault for logins, secure notes, API keys, cards and other secrets (see [docs/VAULT.md](docs/VAULT.md))
- Folders and sub-folders, tags and search
- Strong password and passphrase generator
- Secret history with restore, and a recycle bin (30 days, then purged)

### Sharing (see [docs/SHARING.md](docs/SHARING.md))
- Share secrets or whole folders with colleagues in your Entra tenant, with view, edit or manage rights
- Shared with me, grouped by owner, with filing into your own folders
- Revoke a share at any time
- One-time share links that open once for anyone with the link, then are destroyed. They are off until an admin turns them on (see [docs/ONE-TIME-LINKS.md](docs/ONE-TIME-LINKS.md))

### Administration (see [docs/TRANSFERS.md](docs/TRANSFERS.md))
- Lock users out: their next API call is refused, and an open page ends within about a minute. An admin can also schedule a lock for a later time
- See a user's secret count and the shares they have given, without any secret names
- Transfer a user's vault when they leave, are dismissed, pass away or change role, with a written reason and approval by a second admin
- Admins never see other users' secrets unless they receive them through an approved transfer or a share
- Audit log search and CSV export for admins, and the activity of each secret for its owner

### Security
- AES-256-GCM encryption with a unique key per secret, wrapped by your Azure Key Vault
- Microsoft Entra ID sign-in, limited to your tenant, with `SharpVault.Admin` and `SharpVault.User` roles
- Managed identity access to Table Storage and Key Vault, no secrets in configuration
- Clipboard auto-clear and idle auto-lock (an admin sets both timeouts on the organisation settings page)
- Safe start-up: outside Development, the hosts refuse to start without the required security settings (see [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md))
- Key rotation: a background job moves every data key to the newest Key Vault key version
- Backup and restore tool with encrypted, tamper-evident backup files (see [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md#backup-and-restore))

## 🔒 Security model

SharpVault uses **server-side envelope encryption**. The design and formats are in [docs/ENCRYPTION.md](docs/ENCRYPTION.md).

```
Secret value ──► AES-256-GCM (random data key + nonce) ──► Encrypted value ──► Azure Table Storage
                         │
      Data key ──► wrapped by Key Vault key (RSA-OAEP-256) ──► Wrapped key stored with the secret
```

How it works:

- AES-256-GCM envelopes (version 1) with a random data key per item. The purpose, item id and owner id are bound to each ciphertext as associated data.
- A Key Vault key wrap provider (RSA-OAEP-256, through the app's managed identity). You provision the vault, the key and the role assignment when you deploy, see [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md).
- A development key wrap provider for local runs. It refuses to run outside the Development environment, and the AppHost generates its key material.
- Entra ID sign-in is limited to one tenant. The API accepts only v2 access tokens for its own scope, from the configured tenant, with a `SharpVault.User` or `SharpVault.Admin` role. Every request also checks the user's lock status. Setup is in [docs/ENTRA-SETUP.md](docs/ENTRA-SETUP.md).

Secret values and notes stay hidden until someone with access reveals or copies them, and every reveal and copy is audited before the text is returned. Names and other metadata are decrypted to build lists and search results. The vault rules are in [docs/VAULT.md](docs/VAULT.md) and the storage layout is in [docs/STORAGE.md](docs/STORAGE.md).

One-time links are encrypted in the browser. The key stays in the part of the link that is never sent to the server, so the server cannot read a stored link.

**This is not a zero-knowledge design, on purpose.** Because admins must be able to transfer secrets when people leave, the application (through your Key Vault) can decrypt secrets. Whoever controls your Azure tenant and Key Vault controls access to the data, so protect those accordingly.

## 🏗️ Architecture

SharpVault follows **Clean Architecture**, with all UI in one Razor Class Library.

```
SharpVault/
├── SharpVault.slnx                   # Solution
├── global.json, Directory.Build.props, Directory.Packages.props
├── src/
│   ├── SharpVault.Dtos/              # API contracts shared by the API, the Web and the UI (no logic)
│   ├── SharpVault.Domain/            # Core types
│   ├── SharpVault.Application/       # CQRS via SwartBerg.Mediator, mapping, validation and all features
│   ├── SharpVault.PasswordGeneration/ # Password and passphrase generator (RandomNumberGenerator, EFF word list)
│   ├── SharpVault.Infrastructure/    # Azure Table Storage, encryption and key wrap providers
│   ├── SharpVault.Authentication/    # Entra ID sign-in and the local development sign-in
│   ├── SharpVault.Api/               # ASP.NET Core minimal API host
│   ├── SharpVault.UI.Shared/         # Razor Class Library (shared UI on MudBlazor, API clients)
│   ├── SharpVault.Web/               # Blazor web app host
│   ├── SharpVault.Backup/            # Backup and restore console tool
│   ├── SharpVault.AppHost/           # Aspire orchestration for local development
│   └── SharpVault.ServiceDefaults/   # OpenTelemetry, health checks, security headers, request limits
├── tests/
│   ├── SharpVault.UnitTests/         # Unit and component tests
│   ├── SharpVault.IntegrationTests/  # Api and Web hosts with Azurite (Testcontainers)
│   ├── SharpVault.E2ETests/          # Browser journeys in Chrome
│   ├── SharpVault.AppHost.Tests/     # Aspire AppHost model tests
│   └── SharpVault.Benchmarks/        # Encryption benchmarks
├── eng/
│   └── CoverageGate.cs               # Coverage threshold check used in CI
├── docs/                             # Documentation
└── .github/                          # CI, Dependabot and issue templates
```

## 🛠️ Tech Stack

| Layer        | Technology                                          |
|--------------|-----------------------------------------------------|
| Language     | C# / .NET 10                                        |
| Web UI       | Blazor                                              |
| API          | ASP.NET Core Minimal APIs, OpenAPI, Scalar          |
| Application  | SwartBerg.Mediator (CQRS), Mapster, FluentValidation |
| Storage      | Azure Table Storage (`Azure.Data.Tables`)           |
| Keys         | Azure Key Vault (RSA-OAEP-256 key wrapping)         |
| Auth         | Microsoft Entra ID, Microsoft.Identity.Web (one tenant, app roles); local sign-in for Development runs |
| Theme        | Vault Steel on MudBlazor 9.17.0, self-hosted Archivo and JetBrains Mono, see [docs/THEME.md](docs/THEME.md) |
| Local dev    | .NET Aspire with a persistent Azurite container     |
| Testing      | xUnit, bUnit, Testcontainers (Azurite), AutoFixture, Playwright |

## 🚀 Getting Started

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (Aspire runs Azurite in a container, and the integration tests start one)

You do not need an Entra ID tenant to run SharpVault locally or to run the tests.

### Clone and run

```bash
git clone https://github.com/SwartBergStudio/SharpVault.git
cd SharpVault
dotnet run --project src/SharpVault.AppHost
```

The Aspire dashboard shows the API, the web app and Azurite. Open the web app and pick one of the four local development accounts (two admins and two users) to sign in. Your local data is kept between runs. If you get a certificate error, run `dotnet dev-certs https --trust`.

| To do this | Read |
|---|---|
| Change launch profiles, wipe local data or measure coverage | [docs/LOCAL-DEV.md](docs/LOCAL-DEV.md) |
| Sign in with your own Entra ID tenant | [docs/ENTRA-SETUP.md](docs/ENTRA-SETUP.md) |
| Deploy the API and the web app, rotate keys, back up and restore | [docs/DEPLOYMENT.md](docs/DEPLOYMENT.md) |

### Run the tests

```bash
dotnet test SharpVault.slnx --filter "Category!=Performance&Category!=E2E&Category!=SiteTour&Category!=Container"
```

Integration tests start their own Azurite container with Testcontainers, so Docker must be running. See [docs/TESTING.md](docs/TESTING.md) for the browser, performance and container tests.

## 🗺️ Roadmap

- [x] **v0.1**: Solution foundation, encryption, Table Storage, Entra sign-in limited to one tenant
- [x] **v0.2**: Vault with folders, password generator, secret history
- [x] **v0.3**: Sharing with colleagues and one-time share links
- [x] **v0.4**: User lock, offboarding transfers with second-admin approval, audit log
- [x] **v0.5**: Admin settings, scheduled locks, key rotation, backup and restore, container images
- [ ] **v1.0**: Verified on a real Azure and Entra ID deployment, independent security audit and stable release

## 🤝 Contributing

Contributions are welcome! Please read [CONTRIBUTING.md](CONTRIBUTING.md) first. In short:

1. Create a branch from `main` named `feature/{description}` or `fix/{description}`
2. Commit using conventional commits (`feat:`, `fix:`, `docs:` ...)
3. Open a pull request to `main` for review by the code owner

## 🛡️ Security

**Please do not report security vulnerabilities through public GitHub issues.**

Report vulnerabilities privately through [GitHub Security Advisories](https://github.com/SwartBergStudio/SharpVault/security/advisories/new). See [SECURITY.md](SECURITY.md) for details.

## 📄 License

SharpVault is licensed under the [GNU Affero General Public License v3.0](LICENSE).

In short, you're free to use, study, modify and share SharpVault. If you distribute a modified version, or run one as a network service for others, you must also make your source code available under the AGPL-3.0.

Copyright © 2026 SwartBergStudio

---

<div align="center">

Built with 💜 and C#

⭐ If you find SharpVault useful, please give it a star!

☕ Or support development:

[![Buy Me A Coffee](https://img.shields.io/badge/Buy%20Me%20A%20Coffee-ffdd00?style=for-the-badge&logo=buy-me-a-coffee&logoColor=black)](https://buymeacoffee.com/swartbergstudio)

</div>
