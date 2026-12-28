# HomeFlow

[![Quality](https://github.com/F-MED/HomeFlow/actions/workflows/quality.yml/badge.svg)](https://github.com/F-MED/HomeFlow/actions/workflows/quality.yml)
[![Security](https://github.com/F-MED/HomeFlow/actions/workflows/security.yml/badge.svg)](https://github.com/F-MED/HomeFlow/actions/workflows/security.yml)

A shared household board designed for a wall-mounted Galaxy Tab S6. Run it on a desktop at home, open it on the tablet and take the shopping list with you on a phone. The default language is Brazilian Portuguese. Individual profiles can switch to English.

![HomeFlow dashboard running with fictional household data](docs/dashboard.png)

## A day with HomeFlow

- **Before breakfast** — Check overdue chores, pick a profile and move a card by touch or drag. Add photos, steps, owners, rooms, deadlines and work windows. Optional rotation skips absent members. Optional review holds points until approval.
- **At the store** — Check off quantities on the [phone shopping list](docs/shopping.png). Offline additions and purchases queue locally. Returning to the home network reconciles them with purchases already confirmed through WhatsApp.
- **Around the house** — Photograph a leak and send a caption in WhatsApp. Review the proposed card before saving. Use the tablet microphone for hands-free drafts. A filter change completed a week late can move the next service date by a week.
- **At the end of the day** — Review XP, achievements and the family goal. Redeem points for household rewards. Adults can enable PIN-protected accounts, expenses, transfers, installments, bills, budgets, splits and CSV imports.

![Three-column household Kanban](docs/board.png)

## Try it locally

Use Node.js 24.15+ on the 24.x line and the .NET 10 SDK. The demo uses fictional data in memory. Changes disappear when the process exits. Keep it on loopback because pairing is automatic.

```sh
npm ci --ignore-scripts
npm run build
dotnet restore HomeFlow.slnx --locked-mode
DEMO=true dotnet run --project src/Host --urls http://127.0.0.1:5080
```

In PowerShell, replace the last line with these two lines in a fresh terminal.

```powershell
$env:DEMO = "true"
dotnet run --project src/Host --urls http://127.0.0.1:5080
```

Open [the local dashboard](http://127.0.0.1:5080). Select **Fábio** and use demo PIN `123456` to try the protected settings. To test maintenance, open **Manutenção**, register an appliance, complete its service card and check the history and next due date.

## Install at home

Follow the [deployment and restore guide](docs/operations.md) before entering personal data. The Compose stack runs ASP.NET Core, PostgreSQL, Redis and Caddy. An optional backup container encrypts snapshots locally and can copy them to Google Drive. The tablet connects over private HTTPS. Only the dedicated WhatsApp route needs public ingress.

[Connect voice, WhatsApp and smart devices](docs/integrations.md) when ready. External services require your own configuration. SmartThings, Alexa and Google Home use Home Assistant as the bridge. Browser wake detection needs a compatible active browser.

## Engineering

The [architecture guide](docs/architecture.md) explains the modular monolith, SOLID boundaries, database design and cloud migration path. Angular 21 uses standalone components, signals and CDK drag and drop. The server builds and serves the client from one origin.

```sh
npm run check
npm run build
npm test
dotnet restore HomeFlow.slnx --locked-mode
dotnet format whitespace HomeFlow.slnx --no-restore --verify-no-changes
dotnet test tests --no-restore --settings tests/coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
npx playwright install chromium
npm run e2e
```

For full coverage, provide `TEST_DB` pointing to a **disposable** PostgreSQL 17 database and run Redis on localhost port 6379 before testing. Run `python3 tools/coverage.py` after both instrumented suites. The [Quality workflow](.github/workflows/quality.yml) provisions those services, runs Chromium workflows, builds Compose, restarts the host and restores a real snapshot into a second database. It gates server and client line coverage at 95%, domain and application lines at 99%, and branches at 80% server / 85% client. [Security](.github/workflows/security.yml) runs CodeQL and audits direct and transitive dependencies. Dependabot tracks updates.

This release targets one household per deployment. Public sign-up, billing, bank connections and automated payments are outside its scope. Keep private configuration, receipts and backups outside version control.
