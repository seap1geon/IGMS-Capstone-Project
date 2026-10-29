# Working on IGMS

## Scope and communication

- Follow the current user request. The user's default work area is Authentication and SystemAdmin in WebAdmin/WebAPI; keep implementation and documentation within that area unless the user expands the scope.
- Inspect adjacent modules when needed to establish a dependency or risk. Explain cross-module changes before expanding implementation scope.
- For planning or review requests, produce findings and decisions before changing application code, schema, or runtime configuration.
- Communicate in Vietnamese unless requested otherwise. Report what changed, what was verified, and what still needs a decision or an environment check.

## Navigation

- `src/Core/IGMS.Domain`: entities and domain types.
- `src/Core/IGMS.Application`: DTOs and application interfaces.
- `src/Infrastructure/IGMS.Persistence`: EF Core context, mappings and migrations.
- `src/Infrastructure/IGMS.Infrastructure`: authentication, invitations, email, MQTT and other implementations.
- `src/Presentation/IGMS.WebAdmin`: MVC portal, cookie authentication, controllers and views.
- `src/Presentation/IGMS.WebApi`: HTTP API, JWT authentication and telemetry endpoints.
- `src/Presentation/IGMS.MobileApp`: MAUI client; verify implementation before claiming mobile support.
- For account invitation work, read the **Account invitations and first-time password setup** section of `README.md`, then inspect `IAccountInvitationService`, `AccountInvitationService`, `AuthService`, and the relevant web/API controllers.
- For environment setup, consult `SetupGuide.md` and current project configuration. Treat README architecture and feature descriptions as intent until checked against code.

## Authentication and SystemAdmin

- Trace authorization through both WebAdmin and WebAPI. Check anonymous, authenticated, wrong-role, and stale-session behavior on each affected entry point.
- Keep role checks distinct from garden/device access checks. Derive allowed resources from the authenticated user and server-side records.
- For account lifecycle changes, trace invitations, activation, login, external login, password recovery, refresh tokens, account disabling and role changes. Preserve existing-account behavior unless a change is requested.
- Validate state-changing portal actions for antiforgery protection. Apply credential rate limits to relevant submission actions and verify normal GET navigation still works.
- For redirect changes, verify anonymous, authenticated and stale-cookie paths, including `/`, login, dashboard and logout.
- Trace audit coverage through direct API calls as well as portal actions. Keep secrets, passwords, activation links and raw tokens out of logs and reports.

## Verification

- Build the affected web projects individually; building the whole solution may require unrelated MAUI workloads:
  - `dotnet build src/Presentation/IGMS.WebAdmin/IGMS.WebAdmin.csproj`
  - `dotnet build src/Presentation/IGMS.WebApi/IGMS.WebApi.csproj`
- If a build fails because generated files are locked, stop overlapping builds and retry sequentially with `-m:1`; inspect the actual error before changing code.
- For invitations, read `README.md` and `tests/IGMS.InvitationChecks/Program.cs` before running `dotnet run --project tests/IGMS.InvitationChecks`. Build WebAPI first. The harness creates/removes a uniquely named QA database and starts local services; use an isolated QA environment.
- Discover prerequisites and commands from each existing harness before using `tools/IGMS.FlowTests` or `tools/IGMS.SystemAdminChecks`. These local folders may be absent in another checkout.
- Run checks appropriate to the change. Distinguish build, HTTP/Identity/SQL integration, browser, SMTP stub, real inbox delivery, real OAuth and physical hardware results.
- Record the code revision, environment, checks, result and material limitations. Previous QA reports are historical evidence, not a fresh test run.
- Documentation-only work requires link/content/diff checks; run application tests when behavior changes or a specific unresolved question requires them.

## Data and runtime

- Read connection settings without printing secrets. Verify the target database before migrations or QA execution; keep QA separate from business data.
- Local Docker SQL Server normally uses host port `14333`; verify current configuration and service readiness. Starting the apps can apply migrations: inspect startup behavior before launching against an existing database.
- For realtime work, inspect `/hubs/telemetry`, token acquisition, the configured WebAPI URL, and garden subscription authorization together.
- Simulator MQTT and a sender-provided `Device` label do not prove physical hardware acceptance or device authentication. Require separate evidence for sensor ingestion and relay execution.

## Git and artifacts

- Check status and diff before edits. Preserve existing user changes; report only changes made for the current task.
- In this repo, “dev” means `develop`. Verify local/remote refs before comparisons; identify a cached remote ref as such when it has not been refreshed.
- Keep EF migrations in Git. Keep credentials in environment variables or untracked local configuration.
- The root `.gitignore` excludes local documentation, `/tools/`, `/tests/`, `Progress.md` and generated report/output folders, with narrow exceptions for the three workflow files in `docs/agents/`. Verify tracking with `git ls-files` and `git check-ignore`; a local file is not automatically a shared deliverable.
- Put generated reports, screenshots and QA output in ignored work folders. Add ignore rules for newly created local work folders. Choose narrow exceptions when sharing maintained tests or documentation; avoid broadly unignoring generated content.
- Keep `AGENTS.md` shareable. Commit, push, history rewrites and publication follow the user's requested Git workflow; creating this file alone is not a request to perform them.

## Agent skills

### Issue tracker

Use GitHub Issues in `seap1geon/IGMS-Capstone-Project` for agreed specs and tickets. Read `docs/agents/issue-tracker.md` before tracker operations.

### Triage labels

Use the five default status labels mapped in `docs/agents/triage-labels.md`; verify remote availability before applying labels.

### Domain docs

Use a single root glossary and shared ADR directory. Read `docs/agents/domain.md` when exploring terminology or recording decisions.

### Workflow selection

- Use Ask Matt to select a workflow for the current problem, rather than running every skill in sequence.
- Before a formal branch review, establish the comparison ref and the requirement/spec source. Keep documented-standard findings separate from requirement findings.
- Before TDD, agree the public behavior and test boundary. Prefer existing HTTP/application interfaces and behavior assertions over tests coupled to private implementation.
- Before publishing specs or tickets, read `docs/agents/issue-tracker.md` if it exists. If no tracker is configured, use `setup-matt-pocock-skills` to agree one with the user.
- When domain terms or design decisions matter, read `GLOSSARY.md` and relevant `docs/adr/` entries if present. Create them when terms or decisions are resolved; distinguish current behavior from proposed policy.
- Keep temporary plans and dated QA results outside this file. Read local `Progress.md` when planning milestones, then verify its claims against current code and evidence.
