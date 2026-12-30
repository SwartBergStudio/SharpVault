# Deployment

This document covers running the API and the Web outside the AppHost, building the container images and running the backup tool. The AppHost and local mode need none of these steps. The repository has no Azure templates. You create the Azure resources, roles and settings yourself.

Angle brackets, such as `<account>`, stand for your own values. Put real values in the secret store or in environment variables. Never commit them.

## Not verified against Azure

Nothing here has run against a real Entra tenant, Key Vault, Azure Table Storage or a container orchestrator. The tests used Azurite and fakes. Check these in a test deployment first:

- Key Vault key refresh with a real vault. The code refreshes the wrapping key version with fakes only. Whether the Key Vault Crypto Service Encryption User role allows the key read that the refresh and the wrap use (`GetKey`) is not checked.
- `ProtectKeysWithAzureKeyVault` against a real vault, and the Web start-up check that uses it.
- Whether a Table Storage role can be limited to one table. Azure may only allow account-level scope.
- Whether the API identity needs account-level rights to list tables at start-up.
- Whether the Storage Table Data Reader role is enough for the backup's full table scans.
- The headers that your ingress sends, and the `Host` header on health probes.
- Entra sign-in, the Microsoft Graph directory search and the `User.ReadBasic.All` consent.
- Table Storage transaction behaviour and throughput. Only Azurite was used.
- The container images in a real orchestrator, including their probes, the workload identity and the port.

## Identities and roles

Use managed identities. Do not use account keys or SAS tokens.

| Identity | Resource | Role | Why |
|---|---|---|---|
| API | Storage account named in `ConnectionStrings:tables` | Storage Table Data Contributor | Reads and writes the tables. Creates any missing table at start-up, including `DataProtectionKeys`. |
| API | Key Vault key in `Encryption:KeyVaultKeyId` (the key encryption key) | Key Vault Crypto Service Encryption User | Wraps and unwraps data keys. Scope it to this key if your vault allows it. |
| API | Microsoft Graph | Application permission `User.ReadBasic.All`, with admin consent | Directory search for sharing in Entra mode. |
| Web | Storage account that holds `DataProtectionKeys` | Storage Table Data Contributor | Reads and writes the shared sign-in key ring. Scope it to the table if Azure allows it. |
| Web | Key Vault key in `DataProtection:KeyVaultKeyId` (a separate key) | Key Vault Crypto Service Encryption User | Protects the key ring. |
| Web | Entra app registration | A federated credential from a managed identity (see [ENTRA-SETUP.md](ENTRA-SETUP.md#3-register-the-web)) | Signs the Web in. The Web refuses a client secret outside Development. |
| Backup operator | Storage account named in `ConnectionStrings:tables` | Read access to every table | Runs `backup` (see [Backup and restore](#backup-and-restore)). |
| Restore operator | Target storage account | Storage Table Data Contributor, and the right to create tables | Runs `restore`. |

Key Vault Crypto Service Encryption User is the smallest built-in role that allows reading the key, `wrapKey` and `unwrapKey`. The broader Key Vault Crypto User role also works, but it allows signing and decrypting too.

The Web needs write access to `DataProtectionKeys`. Only the Web identity should have that write access. Two points limit this:

- The API creates the tables in its own storage account, so the API identity's Storage Table Data Contributor role on that account also covers `DataProtectionKeys`. A role on one table would not stop it. Only a separate storage account for the key ring keeps the API identity out.
- If Azure does not allow a table-level role, giving the Web identity this role on the shared account gives the Web write access to every table, including `Vaults` and `Users`. Use a separate storage account for the key ring in that case.

With a separate storage account, the API does not create `DataProtectionKeys` there. It creates tables only in the account named by `ConnectionStrings:tables`. Create the `DataProtectionKeys` table in that account yourself before the first Web start. The Web never creates tables.

The Web also needs its own Key Vault key. Do not give the Web identity any right on the key encryption key. A separate key keeps a compromised Web from unwrapping vault data keys.

## Settings for the API

Environment variable names use `__` in place of `:`. Outside Development, the API refuses to start when a required setting is missing or invalid. The message is a fixed text and does not repeat the value.

| Setting | Required outside Development | Example | Without it or with a bad value |
|---|---|---|---|
| `ConnectionStrings:tables` | Yes | `https://<account>.table.core.windows.net/` | Startup fails. Connection strings, account keys and SAS tokens are refused. |
| `Encryption:KeyVaultKeyId` | Yes | `https://<vault>.vault.azure.net/keys/<kek-name>` | Startup fails. Use the versionless key id, with no version segment. |
| `AzureAd:TenantId` and `AzureAd:ClientId` | Yes, both or neither | `<tenant-guid>`, `<api-client-guid>` | Startup fails if only one is set, or if neither is set. |
| `WebGateway:Key` | Yes | A value of at least 32 characters from the secret store | Startup fails. The same value must be on the Web. |
| `AllowedHosts` | Yes (new) | `api.example.com` | Startup fails if the value is missing or blank, or if any entry contains `*`. |
| `ForwardedHeaders:Enabled` | Yes (new) | `true` | Startup fails unless it is set to `true` or `false`. |
| `ForwardedHeaders:KnownNetworks:0` or `ForwardedHeaders:KnownProxies:0` | Yes when `Enabled` is `true` (new) | `<ingress-cidr>` | Startup fails if no entry is listed, if an entry is not an IP address or a network, or if an entry trusts every address (`0.0.0.0`, `::` or a prefix length of 0). |
| `ForwardedHeaders:ForwardLimit` | No (new). Default `1`, range `1` to `5` | `1` | Startup fails outside the range. Use the number of proxies between the client and this host. |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | Must not be `true` (new) | (not set) | Startup fails. This setting makes the framework trust any caller's forwarded headers. Use `ForwardedHeaders:*` instead. |

Optional settings. The defaults apply when a setting is not set. A value outside its range stops the API at start-up.

| Setting | Default | Range |
|---|---|---|
| `KeyRewrap:Enabled` | `true` | On or off |
| `KeyRewrap:InitialDelay` | `00:05:00` | 0 to 1 hour |
| `KeyRewrap:Interval` | `00:15:00` | 1 minute to 24 hours |
| `KeyRewrap:LeaseDuration` | `00:05:00` | 1 to 30 minutes |
| `KeyRewrap:MaxKeysPerRun` | `1000` | 100 to 10,000 |
| `KeyRewrap:RecheckInterval` | `24:00:00` | 1 hour to 7 days |
| `Encryption:KeyVaultRefreshInterval` | `01:00:00` | 5 minutes to 24 hours. Used only with the Key Vault provider |
| `VaultRateLimits:RevealsPerMinute` | `60` | 1 to 100,000. See [Shared reveal limit](#shared-reveal-limit) |
| `VaultRateLimits:SharedReveals` | `true` | On or off. `false` gives each API instance its own reveal limit |
| `ScheduledLocks:Enabled` | `true` | On or off |
| `UserAccess:DeniedAuditInterval` | `00:15:00` | 1 minute to 24 hours |
| `Tenancy:AllowGuests` | `false` | Used until an admin saves organisation settings |
| `OneTimeLinks:Enabled` | `false` | Used until an admin saves organisation settings |
| `OneTimeLinks:MaxLifetime` | 7 days | Used until an admin saves organisation settings |
| `Transfers:RequestLifetime` | 7 days | Used until an admin saves organisation settings |
| `SessionTimeouts:IdleLockTimeout` | `00:15:00` | Used until an admin saves organisation settings |
| `SessionTimeouts:ClipboardClearDelay` | `00:00:30` | Used until an admin saves organisation settings |

After an admin saves the organisation settings once, the stored values replace the four `Tenancy`, `OneTimeLinks` and `Transfers` values and the two `SessionTimeouts` values. Changing the configuration then has no effect. The settings page is at `/admin/settings`.

Example for the API (placeholders only):

```
AllowedHosts=api.example.com
ForwardedHeaders__Enabled=true
ForwardedHeaders__KnownNetworks__0=<ingress-cidr>
ForwardedHeaders__ForwardLimit=1
ConnectionStrings__tables=https://<account>.table.core.windows.net/
Encryption__KeyVaultKeyId=https://<vault>.vault.azure.net/keys/<kek-name>
WebGateway__Key=<at-least-32-characters-from-the-secret-store>
AzureAd__TenantId=<tenant-guid>
AzureAd__ClientId=<api-client-guid>
```

## Settings for the Web

The Web has the same host rules for `AllowedHosts` and `ForwardedHeaders`. Its own required settings are below.

| Setting | Required outside Development | Example | Without it or with a bad value |
|---|---|---|---|
| `DataProtection:TableServiceUri` | Yes (new) | `https://<dp-account>.table.core.windows.net/` | Startup fails. It must be an absolute `https` URI with path `/`, and no query, user information, fragment or connection string. |
| `DataProtection:KeyVaultKeyId` | Yes (new) | `https://<vault>.vault.azure.net/keys/<dp-key-name>` | Startup fails. It must be an `https` key id with a `/keys/` path and no query. A key id without a table URI also fails. |
| `AzureAd:TenantId`, `AzureAd:ClientId` | Yes | `<tenant-guid>`, `<web-client-guid>` | Startup fails, as on the API. |
| `AzureAd:ClientCredentials:0:SourceType` | Yes | `SignedAssertionFromManagedIdentity` | Startup fails without an allowed credential. A client secret always fails. The managed identity settings your Microsoft Identity Web version needs are not covered here. |
| `SharpVaultApi:BaseAddress` | Set it for any host outside Aspire | `https://<api-host>/` | The default in `appsettings.json` is an Aspire service name, and it does not resolve outside Aspire. |
| `SharpVaultApi:Scopes:0` | Yes in Entra mode | `api://<api-client-guid>/access_as_user` | Startup fails. |
| `WebGateway:Key` | Yes | The same value as the API | The Web starts, but every one-time link open fails and the Web logs a warning. Links work only when both hosts have the same key. |
| `AllowedHosts` | Yes | `vault.example.com` | Startup fails, as on the API. |
| `ForwardedHeaders:*` | Yes | As on the API | Startup fails, as on the API. |

The Web also reads `IdleLock:Timeout` (default `00:15:00`). The admin settings value takes over when it is stored.

Example for the Web (placeholders only):

```
AllowedHosts=vault.example.com
ForwardedHeaders__Enabled=true
ForwardedHeaders__KnownNetworks__0=<ingress-cidr>
DataProtection__TableServiceUri=https://<dp-account>.table.core.windows.net/
DataProtection__KeyVaultKeyId=https://<vault>.vault.azure.net/keys/<dp-key-name>
SharpVaultApi__BaseAddress=https://<api-host>/
SharpVaultApi__Scopes__0=api://<api-client-guid>/access_as_user
AzureAd__TenantId=<tenant-guid>
AzureAd__ClientId=<web-client-guid>
AzureAd__ClientCredentials__0__SourceType=SignedAssertionFromManagedIdentity
WebGateway__Key=<same-value-as-the-api>
```

## Proxy and allowed hosts

Both hosts run behind an HTTPS ingress or reverse proxy. TLS ends at the ingress.

- **Forwarded headers.** The app reads `X-Forwarded-For` and `X-Forwarded-Proto`. It trusts them only from the addresses in `KnownProxies` and `KnownNetworks`. Every other caller keeps its own connection address, so a client cannot set its own address in the audit log. `ForwardLimit` is the number of trusted proxies between the client and the app.
- **Host header.** The app does not read `X-Forwarded-Host`. The ingress must pass the `Host` header that the client sent.
- **Scheme.** Sign-in redirect addresses use the scheme that the request arrived with. Set `X-Forwarded-Proto` to `https` at the ingress. Otherwise the redirect uses `http`.
- **Allowed hosts.** `AllowedHosts` lists the public host names of that host, separated by semicolons. A request with any other `Host` gets 400. This includes health probes.
- **Web.** Use session affinity (sticky sessions), so a Blazor circuit stays on one instance. Enable WebSockets at the ingress.
- **Local mode.** The local sign-in picker is refused whenever forwarded headers are enabled. Local mode runs only in Development in any case.

The app sends HSTS on every response. Keep HTTPS as the only public scheme.

## Health probes

Both hosts answer `/health` and `/alive` anonymously. Each answer is cached for 5 seconds, and each one holds only the status word (`Healthy`, `Degraded` or `Unhealthy`). The checks never make a call to Key Vault from a probe.

| Host | Path | Checks | Result |
|---|---|---|---|
| API | `/health` | The process. Table storage (the Aspire table check). Key Vault, only with the Key Vault provider. | `Healthy` 200. `Degraded` 200 when the last Key Vault call failed in the last 5 minutes. `Unhealthy` 503 when table storage cannot be reached. |
| API | `/alive` | The process only. | 200 while the process runs. |
| Web | `/health` | The process. The API (its `/alive` answer, with a 2-second timeout). The sign-in key ring (an in-memory protect and unprotect round trip). | `Healthy` 200. `Degraded` 200 when the API does not answer or the key ring check fails. The Web has no `Unhealthy` check, so it returns 200 in every case that the code covers. |
| Web | `/alive` | The process only. | 200 while the process runs, even when the API is down. |

What the states mean for a probe:

- **Liveness:** use `/alive` on both hosts. A Key Vault or API outage does not make it fail.
- **Readiness on the API:** use `/health`. It returns 503 only when table storage is down, because no request can work without it. A Key Vault outage returns 200 with `Degraded`, so it does not take every instance out of rotation.
- **Readiness on the Web:** `/health` returns 200 while the Web runs, and `Degraded` in the body shows that the API or the key ring check failed. A probe that only reads the status code does not see a `Degraded` state. Read the body word if you need that state.
- **Host name:** a probe with a `Host` name that is not in `AllowedHosts` gets 400, so configure the probe to send the public host name.

## Data Protection for the Web

The Web keeps its sign-in cookie keys in the `DataProtectionKeys` table. Each key is encrypted with the Web's Key Vault key before it is stored. Every Web instance reads the same key ring, so a cookie made by one instance is accepted by the others.

- On start, the Web makes one protected round trip. Outside Development it also checks that the key ring uses the table and the Key Vault encryptor. If a check fails, the host does not start.
- Outside Development, the Web ignores any key that is stored without Key Vault encryption, and logs a warning that names the key id.
- On the first start with an empty table, the Web creates one key.
- Requests after start do not read the table again. The key ring is kept in memory.
- In Development with neither setting, the Web uses the framework's file key ring, as before.

The API creates the `DataProtectionKeys` table at its first start with this release, in its own storage account. Deploy the API first (see [Upgrading to this release](#upgrading-to-this-release)).

## Key rotation

### The key encryption key (vault data)

The API runs a background job that moves every wrapped data key to the key version in use. It runs on each API instance, one instance at a time, and every run writes to the audit log. The run times are set by `KeyRewrap:Interval` (15 minutes by default) and `KeyRewrap:MaxKeysPerRun` (1,000 keys per run by default). A large vault takes several runs.

The job rewraps data keys onto the version in use. It does not move the secret values. It does not delete any version.

Each API instance reads the newest key version from Key Vault again on its own. It does this at most once per `Encryption:KeyVaultRefreshInterval` (1 hour by default), and only when it wraps a key. A refresh that fails keeps the current version and is tried again after 1 minute. A new version is therefore in use within one interval, and no restart is needed.

Follow these steps in order.

1. **Check the current version.** Open `/admin/audit` (admins only). Set the date range to include the last rotation, and choose the event type `DataKeyRewrapCompleted`. Confirm that a row exists for the version in use. Its target holds the key id with the version segment. Do not rotate until this row exists.
2. **Add a new version** of the key encryption key in Key Vault. Keep every old version enabled.
3. **Wait for every API instance to pick up the new version.** Wait one `Encryption:KeyVaultRefreshInterval` (1 hour by default). Restarting an instance also picks up the new version at once. An instance that still uses the old version logs a warning that it does not rewrap data keys, and it writes nothing until it refreshes. An idle instance refreshes too, because every rewrap run (15 minutes by default) starts by wrapping a test key. If the warning is still logged after two intervals, look for `Key Vault refresh failed` in its log and check its access to the key.
4. **Wait for `DataKeyRewrapCompleted`** with the new version in its target. The row is written only when every key was rewrapped. If there are unreadable keys, the row is `DataKeyRewrapIncomplete` instead.
5. **Wait at least one `KeyRewrap:RecheckInterval`** (24 hours by default) with no new `DataKeysRewrapped` row. Then wait again if there are any new rows. This covers keys that an instance wrote with the old version after the pass.
6. **Disable the old version.** Never delete it. A disabled version can be enabled again if you need to read an old key.

Rules:

- **Never disable the newest key version.** Disable only an older version, and only after step 5.
- **Never disable an old version after `DataKeyRewrapIncomplete`.** Some keys still use that version. Find and fix the unreadable rows first. The warning in the log names the owner and the row kind, and it never names key bytes.
- **A disabled version still wraps on an instance that has not refreshed yet.** Its later unwraps then fail. Wait for step 5 before you disable anything.
- **To go back, add another new version.** Do not enable an old version again. The job keeps a list of the versions it has moved away from (the last 50). An instance on one of those versions writes nothing, and the job does not move keys back to it.
- The job can refuse only the versions it has recorded. Wait for `DataKeyRewrapCompleted` before the first rotation after an install.

Audit events for this job:

| Event | Number | Written when |
|---|---|---|
| `DataKeysRewrapped` | 110 | A run rewrapped, or failed to rewrap, at least one key. One row per run. |
| `DataKeyRewrapCompleted` | 111 | Every key uses the target version. |
| `DataKeyRewrapIncomplete` | 112 | The pass ended, but some keys could not be read and still use an older version. |

All three rows use the System actor. Their target is the key id.

### The Web's Data Protection key

The Web uses its own Key Vault key for the key ring. Keep every old version enabled for at least as long as a cookie made with it could still arrive. Use at least 90 days plus the session lifetime. That figure is a safe estimate and is not tested. Disable an old version only after the new one has been in use for that time.

### The WebGateway key

Change `WebGateway:Key` on both hosts in the same deployment. Until both hosts have the same key, opens of one-time links fail with the generic not-found answer. No link is consumed by a failed proof.

## Scaling limits

The API and the Web can run as several instances. The table shows what is shared and what is per instance.

| Concern | Scope | Effect with several instances |
|---|---|---|
| Web sign-in key ring | Shared (`DataProtectionKeys`) | Any instance accepts a cookie from any other. |
| Web circuits | Per instance | Needs session affinity at the ingress. |
| Web MSAL token cache | Per instance | A failover means one extra sign-in. |
| Sign-out and lock | Shared through the API's `SessionRevocations` table | A signed-out session ends on every Web instance within about a minute. |
| Failed shared revoke on the Web | Per Web instance, in memory | The Web retries a failed revoke every 30 seconds, up to 10 times. A restart drops the queue. See [ENTRA-SETUP.md](ENTRA-SETUP.md#8-running-more-than-one-instance). |
| Lock status cache (`UserAccess:CacheTtl`, 5 seconds) | Per API instance | A lock takes effect everywhere within the cache time. |
| Organisation settings cache | Per API instance, 15 seconds | A change reaches other instances within 15 seconds. |
| Key Vault wrapping key | Per API instance | Each instance refreshes the key version within one `Encryption:KeyVaultRefreshInterval`. |
| Reveal limit | Shared (`RevealCounters`) when `VaultRateLimits:SharedReveals` is `true` | One limit per user across all instances. See [Shared reveal limit](#shared-reveal-limit). |
| Other rate limits | Per instance | With N instances, the effective limit is about N times the configured value. A shared limiter is open. |
| Denied-access audit throttle | Per API instance | One `LockedUserDenied` row per locked user per instance per `UserAccess:DeniedAuditInterval`. |
| Idle tracking | Per Web instance and session | Affinity keeps a session on one instance. |
| Transfer runner wake-up | Per instance | Other instances pick up a new approval at their next poll (15 seconds by default). |
| Key rewrap and scheduled locks | One instance at a time | A lease in the `Maintenance` table makes the other instances skip a run. |
| Reveal counter purge | Every instance, no lease | Each instance deletes the same old counter days. Deleting a day twice is harmless. |

## Shared reveal limit

Four actions share one limit: revealing a vault secret, a history value or a shared item, and reading a secret to make a one-time link. Opening a one-time link has its own limit for each client address. It is `VaultRateLimits:RevealsPerMinute` (60 by default) for each user, across all API instances. It is on by default (`VaultRateLimits:SharedReveals`).

- **The window** is the UTC clock minute. A burst across a minute boundary can give up to twice the limit within a few seconds.
- **Rejections** return 429 with an empty body and `Retry-After`, in seconds to the next minute.
- **The per-instance limit still runs first**, with the same number. The shared limit adds to it.
- **Storage cost.** The counter is one row per user per UTC minute that had a reveal, in a partition per UTC day (table `RevealCounters`, see [STORAGE.md](STORAGE.md#tables)). Each reveal that is allowed costs two more Table Storage calls on the instance: a point read, and a replace with an ETag, or an insert for the first reveal of that minute. A conflict repeats the write, up to 8 attempts. If all 8 attempts conflict, the reveal is refused with 429. The counter's p95 is at or under 100 ms in the Azurite test. That is not measured on Azure.
- **Purge.** Every instance deletes counter days that are 1 to 7 days old, on the `RecycleBinPurge` schedule (every 6 hours by default). It needs no lease. Today's partition is kept.
- **Counter failure fails closed.** When the counter cannot be read or written, the reveal returns 503 with the title `The reveal limit could not be checked. Try again.`. It returns no value and writes no reveal audit row. The instance logs a warning with the exception type only, and it counts the failure in `sharpvault.reveal_limit.store_failures`.
- **A lost reply** on a counter write can count one reveal twice. That errs on the safe side.
- **With `SharedReveals` set to `false`**, each API instance keeps its own limit, so N instances allow N times the limit again. No counter calls are made.

## Metrics and alerts

The API and the Web publish OpenTelemetry metrics. The metrics leave the process only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set. Without it, nothing is exported. The tags hold enum values only, never ids, names or values. An unknown value is tagged `unknown`.

| Instrument | Tags | Meaning |
|---|---|---|
| `sharpvault.audit.entries` | `event` (the event name), `outcome` (`written` or `failed`) | One count per audit write. A failed write is also thrown to the caller. |
| `sharpvault.job.runs` | `job` (`recycle-bin-purge`, `transfer-jobs`, `one-time-link-purge`, `scheduled-locks`, `data-key-rewrap`, `session-revocation-purge`, `reveal-counter-purge`), `outcome` (`completed` or `failed`) | One count per background run. A run stopped by host shutdown is not counted. |
| `sharpvault.transfer.step_failures` | `state` (the transfer state) | A transfer step that failed. The exception type stays in the logs. |
| `sharpvault.reveal_limit.rejections` | none | A reveal refused by the shared limit. |
| `sharpvault.reveal_limit.store_failures` | none | A reveal refused because the counter could not be checked. |
| `sharpvault.keyvault.refreshes` | `outcome` (`adopted`, `unchanged` or `failed`) | One count per refresh of the wrapping key version. `adopted` means the version changed. |
| `Microsoft.AspNetCore.RateLimiting` (built-in meter) | Framework tags | Requests refused by the per-instance limits. |

Suggested alerts. These are suggestions. No alert is configured in this repository, and none has been tested.

| Alert | Rule |
|---|---|
| Audit write failed | Any `sharpvault.audit.entries` with `outcome=failed` in 5 minutes. A row that was not written is a gap in the log. |
| Job failing | `sharpvault.job.runs` with `outcome=failed` for 3 runs in a row for one job. |
| Rewrap stalled | No `data-key-rewrap` run with `outcome=completed` in 2 `KeyRewrap:Interval`s. |
| Transfer step failing | Any `sharpvault.transfer.step_failures` in 1 hour. |
| Reveal counter failing | Any `sharpvault.reveal_limit.store_failures`. |
| Key Vault refresh failing | `sharpvault.keyvault.refreshes` with `outcome=failed` and no `adopted` or `unchanged` for 3 hours. |
| Health degraded | `/health` body reads `Degraded` for 10 minutes. The status code stays 200, so read the body. |

The audit events to watch in `/admin/audit` are listed in [Monitoring](#monitoring).

## Container images

The repository builds three container images. They are built as archives in CI, and CI does not push them anywhere.

| Image | Project | Repository name | Serves HTTP |
|---|---|---|---|
| API | `src/SharpVault.Api/SharpVault.Api.csproj` | `sharpvault-api` | Yes |
| Web | `src/SharpVault.Web/SharpVault.Web.csproj` | `sharpvault-web` | Yes |
| Backup tool | `src/SharpVault.Backup/SharpVault.Backup.csproj` | `sharpvault-backup` | No. It runs and exits. |

All three use the base image family `noble-chiseled-extra`, and they run as user `1654`. Use the number in Kubernetes `runAsNonRoot` checks. The API and the Web listen on port 8080, which is the ASP.NET Core base image default. The code sets no port, so use port 8080 in the service and the probes.

Build an image with the .NET SDK (not run in this repository, so check the output before you rely on it):

```
dotnet publish src/SharpVault.Api/SharpVault.Api.csproj -c Release --os linux --arch x64 -t:PublishContainer -p:ContainerImageTag=<tag>
```

Without a registry set, the SDK loads the image into the local Docker daemon. To save an archive instead, as CI does, add `-p:ContainerArchiveOutputPath=<path>.tar.gz`. To push, set `-p:ContainerRegistry=<registry>` and push with your own tooling. Pushing is not set up in the repository.

The images hold only the published output. `appsettings.Development.json` is not copied into the API and Web images, and the publish test checks that no `secrets.json`, `.env`, `.pfx`, `.pem` or `.key` file is in the output.

The API and Web images need the settings in the tables above, set as environment variables or from the secret store. The Backup image needs the settings in [Backup and restore](#backup-and-restore). The image does not set `ASPNETCORE_ENVIRONMENT`, so it runs as Production unless you set it. Outside Development, the settings above are required.

## First deployment checklist

1. Create the Entra app registrations for the API and the Web, as in [ENTRA-SETUP.md](ENTRA-SETUP.md) sections 2 to 4. Use the production `https` host names for the Web's redirect URIs.
2. Create the storage account for the API tables. Create the Key Vault with two RSA keys, the key encryption key and a separate key for the Web. Use RSA 3072 or larger. Enable soft delete and purge protection on the vault. This is recommended, and it is not verified here.
3. Assign the roles in [Identities and roles](#identities-and-roles). Grant the Graph permission and admin consent for the API.
4. If the key ring uses a separate storage account, create the `DataProtectionKeys` table in it.
5. Set the API settings, then start the API. Check `/alive` and `/health`.
6. Wait for the first rewrap pass, which starts about 5 minutes after the API starts by default. Check `/admin/audit` for `DataKeyRewrapCompleted`. An empty deployment writes this row too.
7. Set the Web settings, then start the Web. If it does not start, read the message. Each message names the setting it refers to.
8. Configure the ingress as in [Proxy and allowed hosts](#proxy-and-allowed-hosts). Check that the probes send an allowed `Host` header.
9. Sign in as an admin. Open the Users page and the audit page.
10. Turn on one-time links only when you are ready. Set `OneTimeLinks:Enabled` on the API, or save it in the organisation settings. Then open one link and check that the audit row holds the visitor's address and not the ingress address.
11. Take a first backup and test a restore into a separate account. See [Backup and restore](#backup-and-restore).

## Upgrading to this release

- **Deploy the API first.** It creates the `DataProtectionKeys` table, and the `RevealCounters` table. The Web does not start until the key ring table exists.
- **New start-up errors.** Until `AllowedHosts`, `ForwardedHeaders` and the Web's `DataProtection` settings are set, the hosts refuse to start. The messages name each setting.
- **Reveals now check a shared counter.** `VaultRateLimits:SharedReveals` is `true` by default. Each reveal makes two more storage calls. Set it to `false` if the storage cost is a concern, and accept that the limit is then per instance.
- **Everyone signs in once more.** The Web's cookie protection now uses the application name `SharpVault.Web` in every environment. Cookies from before the upgrade are refused. Local developers sign in once more too.
- **No data migration.** The new tables start empty. The lock schedule columns on users and the lease columns start empty, and every new column accepts an empty value. The organisation settings start with the configuration values until an admin saves them.

## Monitoring

Watch these audit events in `/admin/audit`: `DataKeyRewrapIncomplete`, `ScheduledLockFailed` (a scheduled lock was not applied because it would have removed the last active admin), and a rising number of `LockedUserDenied` rows. Watch the logs for the warning that an instance still uses an outdated key version, and for an error that a key rewrap run stopped. The log text holds counts, ids, exception type names and key ids. It never holds key bytes or secret values. The metrics and suggested alerts are in [Metrics and alerts](#metrics-and-alerts).

## Backup and restore

The backup tool is `src/SharpVault.Backup`. It copies the Table Storage tables of one deployment into a folder, encrypted, with a signed manifest. It restores that folder into empty tables. It is a separate program. It does not run inside the API or the Web. It does not call Key Vault, because the wrapped keys are copied as stored.

### Read this first

- **Losing the backup key makes every backup unreadable.** The backup key is not in Key Vault, and this tool does not back it up. Keep it in a secret store that is not in the backup folder or the storage account.
- **Losing the Key Vault key makes the data unreadable.** Every secret's data key is wrapped by the key encryption key in Key Vault. A backup holds those wrapped keys. A restore needs the same key and every key version that the data uses. Without them, every secret is unreadable, even with a good backup.
- **This tool does not back up Key Vault.** Protect the vault with soft delete and purge protection, and use Key Vault's own backup options. This is recommended, and it is not verified here. Check the key versions yourself (see [Before a restore](#before-a-restore)).

### Roles

- **Backup:** the identity that runs `backup` needs to read every table in the account named by `ConnectionStrings:tables`. Storage Table Data Reader is expected to be enough, but that is not verified.
- **Restore:** the identity that runs `restore` needs Storage Table Data Contributor on the target account, and the right to create tables. The restore creates the `Maintenance` table if it is missing.
- **Key Vault:** the API that runs after a restore needs the same key versions and the Crypto Service Encryption User role, as in [Identities and roles](#identities-and-roles).

### Creating and keeping the backup key

The key is 32 random bytes, in base64. It encrypts the backup files (AES-256-GCM, with keys derived by HKDF-SHA256). The tool reads it from the `Backup__Key` environment variable. It never accepts the key on the command line.

1. Generate it, for example with `openssl rand -base64 32`. This command is not run in this repository.
2. Store it in a secret store that is not in the backup folder and not in the storage account.
3. Keep a second copy with a second person or in a second secret store. If the only copy is lost, the backups cannot be read.
4. Write down where the key is kept, and which backup folders it opens.

The tool prints exception type names and error codes only. It never prints the key, a data key or a secret value.

### Settings for the backup tool

| Setting | Required | Example | Notes |
|---|---|---|---|
| `Backup__Key` | Yes | (32 bytes, base64, from the secret store) | Any other value fails with exit code 2 and the message `Backup:Key must be base64 of exactly 32 random bytes. Set the environment variable Backup__Key.` |
| `ConnectionStrings__tables` | Yes | `https://<account>.table.core.windows.net/` | Outside Development, an `https` URI with managed identity. A connection string is refused. |

The tool runs as Production unless `DOTNET_ENVIRONMENT` is set to `Development`. It ignores `ASPNETCORE_ENVIRONMENT`. Local runs are in [LOCAL-DEV.md](LOCAL-DEV.md#backup-and-restore-locally).

### Commands and exit codes

| Command | What it does | Storage calls |
|---|---|---|
| `SharpVault.Backup backup --out <directory>` | Reads the tables and writes the backup into `<directory>`. | Reads every table. |
| `SharpVault.Backup verify --in <directory>` | Checks the folder with the key. Prints the tables, the file counts, the backup times and the data key ids. | None. |
| `SharpVault.Backup restore --in <directory> --confirm-rollback` | Verifies the folder, then writes the backup into the target account. | Writes the target tables. |

Exit codes:

| Code | Name | Meaning |
|---|---|---|
| 0 | Done | The command finished. |
| 1 | Usage | The arguments are wrong. The usage line is printed. |
| 2 | Refused | Nothing was read or written. Examples: the key is invalid, the output folder is not new or empty, the storage settings are refused, `--confirm-rollback` is missing, the target has rows, the storage already holds a completed restore or an unfinished restore of another backup, or the manifest names a file or table that is not allowed. |
| 3 | Failed | The integrity check failed, a transfer was active or changed during the backup, the backup is incomplete, the run was cancelled, or something unexpected failed. A failed restore leaves its marker in place (see below). |

Messages the operator will see:

- `The output folder must be new or empty. Nothing was read from storage.`
- `A transfer is active, so the backup stopped. Try again when transfers have finished.` (exit 3)
- `The backup failed its integrity check.` (exit 3)
- `The backup is incomplete and must not be used. It has no manifest, so do not restore from this folder.` (exit 3)
- `A restore rolls this storage back to the backup. Run it again with --confirm-rollback to write anything. Nothing was written.` (exit 2)
- `This storage already holds a completed restore. Nothing was written.` (exit 2)
- `Table <name> in the target holds rows. Restore writes only into empty tables. Nothing was written.` (exit 2)

### Backup files

The folder holds one or more files for each table, named like `Vaults-00001.svbk`, plus `manifest.json` and `manifest.hmac`. A file holds at most 50,000 rows or 32 MiB. On Linux, the tool sets the folder to owner-only (0700) and each file to owner-only (0600). The tool refuses a file that is a link or a reparse point.

A backup holds at most 1,000 distinct data key ids. A deployment with more key versions in use than that cannot be backed up. The backup fails with exit 3.

### What is in a backup

These tables are included: `Users`, `Settings`, `LockSchedules`, `Vaults`, `ShareInbox`, `TransferJobs`, `SessionRevocations`, `AuditLog` and `SecretAuditLog`.

These are not included, and this is on purpose:

- `OneTimeLinks`. Links are not part of a backup. After a restore no link exists, so a link used after the backup cannot come back open.
- `DataProtectionKeys`. This is the Web's sign-in key ring, not vault data. Losing it signs users out.
- `Maintenance`. It holds job leases, job checkpoints and the restore marker. A restore must not bring back an old lease.
- `RevealCounters`. These are short-lived counters for one minute each.

The backup reads the tables while the API runs. Vault partitions are checked for changes during the copy, and a partition that keeps changing is copied again. The tool stops after 5 unstable attempts. The other tables are read in full, so a change made between two tables can appear in one of them and not the other.

The backup refuses to run while a transfer is running or cleaning up. A transfer that waits for approval does not stop it.

### Taking a backup

1. Check the transfers page. If a transfer is running, wait until it has finished. Otherwise the backup exits with code 3.
2. Create a new, empty folder for this backup. Put it somewhere only the operator can read. Do not put it in the repository.
3. Run `SharpVault.Backup backup --out <directory>`. Keep the printed backup id, the start and end times and the data key ids.
4. Run `SharpVault.Backup verify --in <directory>` straight away. It must print `Verification passed` and exit with 0. Keep the output.
5. If you copy the folder, run `verify` on the copy too.
6. Check that each data key id listed by `verify` is enabled in Key Vault (see [Before a restore](#before-a-restore)).

The tool does not schedule itself. Choose a schedule that meets your recovery point target.

### Before a restore

1. **Decide the target.** Use a new storage account, or an account whose listed tables are empty or missing. The restore checks every table in the list, including `DataProtectionKeys`, `OneTimeLinks`, `Maintenance` and `RevealCounters`. If the Web's key ring is in the target account and it has rows, the restore is refused. The key ring should be in its own account, as described in [Identities and roles](#identities-and-roles).
2. **Check the Key Vault key versions.** The `verify` output lists the data key ids. The tool does not check Key Vault, so check each version yourself. For example, `az keyvault key show --vault-name <vault> --name <key> --version <version> --query attributes.enabled`. This command is not run in this repository. Every version must be enabled, and the restored API must use the same key.
3. **Export the audit log of the deployment being replaced**, for the time after the backup. Use the CSV export at `/admin/audit`. The export holds at most 5,000 rows. If it says the result was truncated, narrow the range and export again. The restore rolls the audit log back, so this export is the only record of what happened after the backup.
4. **Stop every API instance.** The API checks the restore marker only when it starts. An instance that is already running keeps its caches, serves requests and writes rows while the restore writes. Stop them all before you restore.
5. **Stop every Web instance, and empty its key ring.** The restore also rolls back the list of signed-out sessions. Without this step, a session that was signed out after the backup can work again until it expires. If the Web uses the `DataProtectionKeys` table of a separate storage account, delete every row in it, but keep the table. The Web makes a new key when it starts, and everyone signs in again.

### Restore

1. Run `SharpVault.Backup verify --in <directory>`. It must pass.
2. Run `SharpVault.Backup restore --in <directory>` without `--confirm-rollback`. The tool prints the rollback warning and the backup times, then exits with 2. Nothing is written.
3. Run `SharpVault.Backup restore --in <directory> --confirm-rollback`. The tool verifies the folder again, writes the restore marker, writes the rows of each table, reconciles the `ShareInbox` table, writes one `DataRestored` audit row, and marks the restore complete. It then prints `Restore <id> completed ... The API may be started now.` and exits with 0.
4. Start the API. It refuses to start while the restore marker is not complete.

Notes on the restore:

- **Verification runs first.** A folder that fails verification writes nothing and leaves no marker.
- **A finished restore cannot run twice.** Running it again on the same storage exits with 2 and writes nothing.
- **A restore that stops part way.** The tool exits with 3, and the restore marker stays. The API will not start. Run `restore` again with the same backup folder. It resumes, and rows already written are replaced with the backup's rows. Only one `DataRestored` row is written.
- **A different backup.** If the storage holds an unfinished restore of another backup, the tool exits with 2. Restore that backup to finish it.
- **The `ShareInbox` table.** The tool drops inbox rows that have no matching share grant, and it adds a row for each grant that has none.

### After a restore

Keep users out until step 5: open the ingress only to the admins who do this work.

1. Start the API and check `/health`. Then start the Web.
2. Check the audit log for one `DataRestored` row (event number 120). Its target is the backup id, and its actor is the System actor.
3. Sign in as an admin. Reveal a secret that existed before the backup. That shows the wrapped keys still open with the Key Vault key.
4. Apply again every change that the exported audit log lists after the backup time:
   - Users locked after the backup are unlocked by the restore. Lock them again.
   - Users unlocked after the backup are locked by the restore. Unlock them again.
   - Shares revoked after the backup come back. Revoke them again.
   - Secrets purged after the backup come back. Purge them again.
   - Transfers completed after the backup are undone. Run them again.
   - One-time links are never in a backup, so no link exists after a restore. Create the ones that are still needed again.
5. Open the ingress to all users.

### Practise a restore

Restore a recent backup into a separate, empty storage account at least once, and do step 3 of [After a restore](#after-a-restore) there. A backup that has never been restored is not known to work. This is recommended, and it is not part of the tests in this repository.

## Not covered yet

- **Key Vault backup and recovery.** The backup tool does not cover Key Vault. Use Key Vault's own options, and check them in a test deployment.
- **Azure-native backups of Table Storage.** They are not described here. Check the current Azure options before you rely on them.
- **Readiness check on the Web that reports `Unhealthy`.** The Web's `/health` never returns `Unhealthy`. See [PROGRESS.md](PROGRESS.md).
- **Shared token cache and shared rate limits.** Only the reveal limit is shared. See [PROGRESS.md](PROGRESS.md).
