# Architecture and data ownership

HomeFlow is a modular monolith. One process hosts HTTP, static Angular assets, SignalR and background workers. One family needs a single consistent view when a chore changes hands, grants points and schedules its next occurrence. A single commit can do all three. One deployable also makes upgrades and restores practical on a household desktop.

## Compile-time boundaries

```mermaid
flowchart LR
  Host["Host · ASP.NET Core"] --> Infrastructure
  Host --> Application
  Infrastructure["Infrastructure · adapters"] --> Application
  Application["Application · commands and ports"] --> Domain["Domain · household rules"]
```

The browser calls the host over HTTPS. The arrows above represent references between .NET projects. [DependenciesPointInward](../tests/Rules.cs) inspects compiled assembly references on every build of the test suite. It rejects outward project references and framework or database dependencies in the core.

| SOLID principle | How the code applies it |
| --- | --- |
| Single responsibility | [Chores](../src/Domain/Chores.cs) owns transitions and recurrence. Inventory manages products and equipment. Ledger allocates money. The host owns HTTP concerns. |
| Open/closed | Implement [IModule](../src/Application/Commands.cs) and register its actions at the composition root. Workspace builds a command map from registrations. Duplicate action names fail during construction. |
| Liskov substitution | Both [stores](../src/Infrastructure/Storage.cs) return independent snapshots and reject stale revisions. Demo and database tests exercise those semantics. |
| Interface segregation | [Ports](../src/Application/Ports.cs) separate photos, state, PIN verification, updates, chat, model inference and device control. A feature can consume only the operations it needs. |
| Dependency inversion | Workflows depend on application-owned interfaces and TimeProvider. [Host](../src/Host/Program.cs) injects implementations. Tests replace real providers without contacting a phone or appliance. |

## Write path

1. The tablet posts a command with a unique request ID and the revision it read. The host checks pairing and the custom request header. Privileged operations require a member with a valid PIN.
2. [Workspace](../src/Application/Workspace.cs) checks recent request IDs, rejects stale edits and dispatches one module. Invariants run on a private snapshot. An exception before saving discards changes.
3. A parameterized update checks both home ID and expected revision. A competing update yields HTTP 409. A successful commit increments the revision and publishes a refresh signal. Clients fetch their own projection. Periodic reads recover missed events.
4. The phone caches static assets separately from its IndexedDB shopping snapshot. It queues additions and purchase changes with their request IDs. Replaying a purchase preserves an existing purchase timestamp. An incompatible edit stops the queue for review. The user can discard local changes and fetch the server copy.

Browser commands retain the last 2,048 IDs. Messaging retains a bounded history of about 4,096 keys including pending drafts. Delivery to external providers is a separate operation. A failed reply after a durable write can leave a saved change without an acknowledgement. Check the list before resending. A durable outbox would be needed for guaranteed retries.

## PostgreSQL 17

[Schema](../src/Infrastructure/schema.sql) is applied on startup. Hangfire manages its own job tables.

```mermaid
erDiagram
  HOMES ||--o{ PHOTOS : contains
  HOMES {
    uuid id PK
    bigint revision
    timestamptz changed_at
    jsonb state
  }
  PHOTOS {
    uuid home PK,FK
    uuid id PK
    text mime
    bytea body
    timestamptz created_at
  }
```

- Each JSONB document contains members and PIN hashes, preferences, tasks, equipment, shopping history, reward redemptions, ledger, command IDs and message drafts. A database constraint checks consistency between the document and row revision. Display names, logos and wake phrases can change independently of the home UUID.
- Photos are tenant-scoped binary rows up to 3 MB. The same database dump includes both metadata and images. Uploads occur before command confirmation, so cancelled or abandoned drafts may leave unreferenced files. Monitor storage. No automatic media garbage collection runs.
- Due dates are local wall-clock values in the household time zone. Purchase events use offsets. Completing a repeating chore produces one successor. The fixed schedule follows the previous due date, while completion-based schedules start at service time. Hangfire checks every five minutes when configured. Redis deduplicates daily reminders by home and task.
- Shared reads omit ledger data, PIN hashes, provider secrets and message history. The avatar selects attribution. A PIN grants administrator privileges. Private data stays in browser memory, and inactivity returns the tablet to the dashboard. Paired devices still have shared access to ordinary tasks, shopping and photos.

## Growth limits

Whole-document updates serialize writes within a household. This fits the intended write rate. Monitor document size, history growth and conflict rates. Introduce versioned schema migrations and split the ledger and long histories into indexed tables as they grow. Preserve atomic task completion and reward accounting.

For a private cloud deployment, keep one container stack, database and provider identity per home, behind private networking. Use managed secrets, persistent keys, managed PostgreSQL and Redis, and encrypted backup storage. Preserve webhook-only public ingress. Shared SaaS would additionally require real account authentication, request-scoped tenant resolution, tenant-specific job queues and SignalR groups, database isolation policies, separate integration credentials, quota controls and cross-tenant tests. The current host binds to one household at startup.
