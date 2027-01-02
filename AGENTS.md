# AGENTS.md

Instructions for AI coding agents and code reviewers working in `orih-labs/imobi-manager`.

## Repository layout

- `apps/api/` — .NET 10 Web API (EF Core 10 + Npgsql, Hangfire, QuestPDF, MailKit, MinIO/LocalDisk storage). Solution: `apps/api/ImobiManager.Api.slnx`.
  - `Common/` — cross-cutting helpers (`BusinessClock`, `ExceptionMiddleware`, `PagedResult`, validators).
  - `Controllers/` — internal REST controllers and `PublicApi/ApiPublicaController.cs` (`/api/publica/v1`).
  - `Data/` — `AppDbContext`, `Configurations/Configurations.cs`, `DbInitializer.cs`, and EF Core `Migrations/`.
  - `Domain/` — entities and enums.
  - `Feeds/` — VRSync portal XML feed adapters (`zap`, `olx`).
  - `Notificacoes/` — billing notification service (`MailKit` SMTP + idempotency via `NotificationLog`).
  - `Pdf/` — QuestPDF generators (contract, receipt, report, inspection, income statement).
  - `Services/` — business logic services.
  - `Storage/` — `IFileStorage` (`LocalDiskStorage`, `MinioStorage`).
  - `tests/ImobiManager.Api.Tests/` — `Unit/` and `Integration/` (PostgreSQL-backed) xUnit tests.
- `apps/web/` — Internal admin panel (React 19, TypeScript, Vite, MUI 9, TanStack Query, React Hook Form, `oxlint`).
- `apps/site/` — Public property site (Next.js 16 App Router, TypeScript, standalone Docker build).
- `scripts/` — `dev-api.sh`, `dev-web.sh`, `dev-site.sh`, `check-secrets.sh`.
- `docs/requisitos.md` — Functional and security requirements.
- `PLANNING.md` — GitHub Project #2 workflow, issue contract, statuses, and priorities.

## Language & PR conventions

- **Code, comments, tests, commit messages, PR/issue text:** English. (Domain identifiers and user-facing PT-BR strings remain in Portuguese.)
- **Commits:** Conventional Commits (e.g. `fix(api): ...`, `fix(web): ...`, `ci(security): ...`, `docs: ...`).
- **PRs:** Reference resolved issues with `Closes #N`. Keep changes minimal and scoped to the task.
- **No secrets:** Never commit credentials, tokens, or `.env` files. Run `./scripts/check-secrets.sh` before pushing.
- **Approvals:** Never force-push or merge without explicit human approval.

## Verification commands

Run only the checks relevant to the changed area:

```bash
# Secrets check (always)
./scripts/check-secrets.sh

# API (.NET 10)
dotnet build apps/api/ImobiManager.Api.slnx --configuration Release
dotnet test apps/api/ImobiManager.Api.slnx --configuration Release --no-build --filter "FullyQualifiedName~.Unit."

# API integration tests (requires PostgreSQL via TEST_POSTGRES env var; runs automatically in CI)
dotnet test apps/api/ImobiManager.Api.slnx --configuration Release --no-build

# Admin panel (apps/web)
cd apps/web && npm run lint && npm run build
# (and `npm test` once present)

# Public site (apps/site)
cd apps/site && npx tsc --noEmit && npm test && npm run build
```

If PostgreSQL is not available locally, **do not** claim integration tests passed — state clearly that they will be verified in GitHub Actions CI.

## Architecture invariants & common pitfalls

### API (`apps/api`)
- **Business timezone:** Always use `IBusinessClock` / `BusinessClock` (`America/Sao_Paulo`) for business dates, PDFs, billing, seeds, and Hangfire `RecurringJobOptions`. Do not use `DateTime.UtcNow` / `DateOnly.FromDateTime(DateTime.UtcNow)` / `ToLocalTime()` for business-day logic.
- **EF Core retrying execution strategy:** `Program.cs` enables `EnableRetryOnFailure()`. Any manual transaction (`BeginTransactionAsync`) **must** be wrapped in `db.Database.CreateExecutionStrategy().ExecuteAsync(...)`, calling `db.ChangeTracker.Clear()` at the start of the delegate.
- **Concurrency control:** Entities use PostgreSQL's `xmin` system column as an EF Core row-version token. Npgsql skips DDL for `xmin` — never leave no-op `AddColumn("xmin")` / `DropColumn("xmin")` calls in migrations.
- **Identifiers & uniqueness:** Sequential codes/numbers use PostgreSQL sequences (`imovel_codigo_seq`, `contrato_numero_seq`), never `CountAsync() + 1`. Startup migrations, seed, and bootstrap run under a `pg_advisory_lock`.
- **Conflict responses:** `ExceptionMiddleware` maps `DbUpdateConcurrencyException` and PostgreSQL `23505` (`UniqueViolation`) to `409 Conflict` ProblemDetails.
- **Notifications:** Deliver to all distinct valid `PartePapel.Locatario` emails per installment, deduplicated by `(MensalidadeId, PessoaId, Type, Date)`. Use `MailKit` (not obsolete `System.Net.Mail.SmtpClient`) with an explicit timeout and session reuse per run.
- **Public API & feeds:** `Site` token is header-only (`X-Api-Token`); `Feeds` token accepts header or `?token=`. Compare tokens with `CryptographicOperations.FixedTimeEquals`. Public responses must never expose owner, contract, fee, or document data.
- **Health checks:** Do not leak connection strings, exception details, or stack traces from `/health`, `/health/live`, or `/health/ready`. Do not call `BuildServiceProvider()` inside DI registration; register typed `IHealthCheck` implementations.
- **Production fail-fast:** Never add hardcoded fallback secrets for `Jwt__Secret`, `ApiPublica__Token`, `ApiPublica__TokenFeeds`, `ConnectionStrings__Database`, `Cors__Origens__0`, or `AllowedHosts`.

### Admin panel (`apps/web`)
- **RBAC alignment:** Keep route guards (`<RequireAdmin>`, `<RequireCorretagem>`) and UI query `enabled` flags aligned with API authorization so `Financeiro` or `Corretor` never trigger automatic `403` calls.
- **Blob downloads & errors:** Endpoints with `responseType: 'blob'` return JSON errors as a `Blob` — parse them in `api/client.ts` before reading `title`. Preserve filenames/extensions via `Content-Disposition` with MIME fallback.
- **Modals & forms:** Reset form state on open (or mount conditionally), submit through `<form>`, validate ranges in React Hook Form, disable submit buttons while `isPending`, and close only after the mutation succeeds.
- **Async races:** Guard detail/edit drawer loaders (`abrirForm`, `abrirDetalhe`) with `try/catch` and a request-sequence ref so stale responses cannot overwrite newer state.
- **Mobile uploads:** Avoid `capture="environment"` on multi-source photo inputs (it blocks gallery selection on mobile browsers). Always clear `e.target.value = ''` after selecting files.
- **React/oxlint:** Avoid calling `setState` synchronously inside `useEffect` (derive state during render or reset via keyed/scoped state).

### CI & GitHub Actions
- Keep top-level `permissions:` minimal (least privilege) and grant write scopes per job only.
- Pin all third-party GitHub Actions to full 40-character commit SHAs with a trailing version comment.
- Never interpolate untrusted `${{ github.event.* }}` values directly inside `run:` scripts; pass them via `env:`.

## Code review checklist

When reviewing a diff or PR in this repository:
1. **Scope:** Is the change minimal and tied to an issue (`Closes #N`)? No dead code or unrelated refactors?
2. **RBAC & data exposure:** Are internal routes/UI guards consistent? Does the public API/feed/health endpoint avoid leaking internal fields or errors?
3. **EF Core & concurrency:** Are manual transactions wrapped in `CreateExecutionStrategy()` with `ChangeTracker.Clear()`? Are migrations free of no-op `xmin` DDL? Are race conditions handled with `FOR UPDATE`, unique indexes, or atomic updates?
4. **Dates & timezones:** Are business dates using `IBusinessClock` instead of raw UTC/local conversions?
5. **Frontend correctness:** Do modals reset/validate and prevent double submits? Are queries gated by role/valid IDs? Are `isError` states handled?
6. **Tests & security:** Are unit/integration tests added or updated for behavior changes? Did `./scripts/check-secrets.sh` pass?
