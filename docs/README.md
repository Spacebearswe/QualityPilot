# QualityPilot

### Control Pilot - Product Environmental and Quality Compliance

Companies need to ensure that all components and materials used in their products comply with applicable environmental regulations, quality standards, and certification requirements.

The challenge is to verify and document that every part meets the required environmental and quality criteria throughout the product lifecycle.

Link to live site: [QualityPilot](https://agreeable-forest-02d8d5810.8.azurestaticapps.net/)

<hr>

## Table of contents

- [About the project](#about-the-project)
  - [Team](#team)
- [User Experience (UX)](#user-experience-ux)
  - [Target audience](#target-audience)
  - [User stories](#user-stories)
- [Design](#design)
  - [Sitemap](#sitemap)
  - [Look and feel](#look-and-feel)
    - [Fonts](#fonts)
    - [Colours](#colours)
    - [Spacing and corners](#spacing-and-corners)
    - [Logo and favicon](#logo-and-favicon)
  - [Accessibility](#accessibility)
- [Features](#features)
- [Technologies used](#technologies-used)
- [Getting started](#getting-started)
- [Testing](#testing)
- [Deployment](#deployment)
- [More documentation](#more-documentation)

## About the project

QualityPilot lets companies to track a projects products and enforce quality
and environment approvals to them.  

### Team

Stefan.

## User Experience (UX)

### Target audience

-**Companies** that designs systems that are using products
  and needs a tool for control of the complience of the products in the system 
- **Manufactures** of the products that they are using.
- **Users** that need to be sure of the quality of the used products.


### User stories

#### Users goals

- Keep track of products that fulfilles both quality and enviromental requirement
- Simple to use
- Enforces fulfillment that only can be granted of users with the right xxx
- Products can be exported and imported between systems
- Fix this!!   Find answers in the FAQ and read the terms and privacy information

#### Project goals

- Build a small, working, well-tested app instead of a big unfinished one
- Keep the code understandable and easy to read
- Make the site accessible and usable on mobile and desktop

## Design

The UI design comes from our wireframes (mobile and desktop).

### Sitemap

| Page                          | Address                                                    |
| ----------------------------- | ---------------------------------------------------------- |
| Home (login)                  | `/`                                                        |
| Products                      | `/products`                                                |
| Parts                         | `/parts`                                                   |
| FAQ                           | `/faq`                                                     |
| Information pages             | `/about`, `/terms`, `/privacy`, `/cookies`, `/contact`, `` |
| Create BOM                    | `/bom`                                                     |
| Not found (any other address) | `*`                                                        |

### Look and feel

Shared colours, typography and component styles are defined in
`src/theme/theme.ts`.

#### Fonts

- Headings: Montserrat.
- Body text and buttons: Open Sans.
- Fonts are loaded through Google Fonts in `index.html`.

#### Colours
--Fix colors!!!

| Purpose                                       | Hex colour |
| --------------------------------------------- | ---------- |
| Primary                                       | `#1f5c3f`  |
| Secondary                                     | `#4b5563`  |
| Success                                       | `#2e7d32`  |
| Warning                                       | `#b45309`  |
| Error                                         | `#c62828`  |
| Page background                               | `#f5f5f5`  |
| Paper background                              | `#ffffff`  |
| Primary text                                  | `#1f2937`  |
| Secondary text                                | `#4b5563`  |
| Text on primary, secondary and status colours | `#ffffff`  |

#### Spacing and corners

- Base spacing unit: 8px.
- Default border radius: 8px.
- Dialog border radius: 16px.

#### Logo and favicon

- Header logo: `public/logo.svg`.
- Matching browser icon: `public/favicon.svg`.

### Accessibility

- Semantic HTML, one `h1` per page and headings in order
- Labels on every input, buttons for actions and links for navigation
- Accessibility rules (`jsx-a11y`) are checked by the linter
- An Accessibility page describes what we have done and what is still missing

## Features

| Feature                                                                       | Status                                  |
| ----------------------------------------------------------------------------- | --------------------------------------- |

# Technologies used

## Frontend

- [React](https://react.dev/) 19 and [TypeScript](https://www.typescriptlang.org/) (strict), built with [Vite](https://vite.dev/)
- [Material UI](https://mui.com/material-ui/) (MUI) for components, with a small theme in `src/theme/theme.ts`
- [React Router](https://reactrouter.com/) with (works on Azure)
- [Vitest](https://vitest.dev/) and [Testing Library](https://testing-library.com/) for tests
- [oxlint](https://oxc.rs/docs/guide/usage/linter) for linting and [Prettier](https://prettier.io/) for formatting
- GitHub Actions and GitHub Pages for CI/CD to Azure

## Backend

- C# 14
- .NET 10
- Entity framework, EF Core 11.0
- Comunicates with fronted with an minimal API
- Solution follows the Clean Code principle



```
/QualityPilot.sln
/src
├── ControlPilot.Domain/               # Layer 1: Entities
│   ├── Entities/                      # Product.cs, UseApproval.cs
│   ├── ValueObjects/                  # Money.cs, Address.cs Not used here yet 
│   └── Exceptions/                    # DomainException.cs
│
├── ControlPilot.Application/          # Layer 2: Use Cases (Refs Domain)
│   ├── UseCases/                      # ex ApplyDiscountCommand.cs Not used yet
│   ├── DTOs/                          # Request/Response records
│   └── DependencyInjection.cs         # AddApplication() extension
│
├── ControlPilot.Infrastructure/       # Layer 3: Adapters (Refs App+Domain)
│   ├── Persistence/                   # AppDbContext, Repositories
│   ├── Repositories/                  # Repository Pattern
│   ├── Migrations/                    # Entity framework Migrations
│   ├── Interfaces/                    # IProductRepository.cs
│   └── DependencyInjection.cs         # AddInfrastructure() extension
│
└── ControlPilot.WebAPI/               # Layer 4: Frameworks (Refs App+Infra)
    ├── Endpoints/                     # ProductEndpoints.cs
    └── Program.cs                     # The Composition Root
````

For future development, Not implemented!!!
To create thumbnails we use an Azure-friendly OSS approach:
•	PDF: PDFium first-page to PNG
•	TXT: SkiaSharp text preview thumbnail
•	DOCX: OpenXML content extraction + SkiaSharp rendered preview thumbnail (not pixel-perfect)
This avoids OS-level office installation and external executable path management, while keeping license cost low.
# Getting started

## Frontend

You need **Node.js 24 LTS** (see `.nvmrc`; Node 22.22 or newer also works) and Git.
Check with `node -v`.

```bash
git clone -----https://github.com/Spacebearswe/qualitypilot.git
cd quality-pilot/frontend
npm install
This frontednd are made for AZURE, do not use: npm run dev
```

Open the address that `npm run dev` prints (normally <http://localhost:5173>).

All the other commands (tests, lint, build, ...) are listed in
[`CONTRIBUTING.md`](CONTRIBUTING.md#commands).

### Debug localy

Start the API first, in a terminal:

```bash
cd C:\Users\User\source\repos\QualityPilot
dotnet run --project src\QualityPilot.Api --launch-profile http
```

Leave it running and check for Now listening on: http://localhost:5063. Then, in a second terminal, restart the frontend:

```bash
cd C:\Users\User\source\repos\QualityPilot\frontend
npm run swa
```

Open http://localhost:4280 to show the frontend

#### Script to run all in one go

```bash
# Define paths
$rootPath = "C:\Users\User\source\repos\QualityPilot"
$frontendPath = "$rootPath\frontend"

# Open Windows Terminal with two tabs running the backend and frontend commands
wt.exe -w 0 new-tab --title "QualityPilot API" -d $rootPath powershell -NoExit -Command "dotnet run --project src\QualityPilot.Api --launch-profile http" `; new-tab --title "QualityPilot Frontend" -d $frontendPath powershell -NoExit -Command "npm run swa"

# Wait a few seconds for the local server to initialize before opening the browser
Start-Sleep -Seconds 5

# Open the application in a new default browser window
Start-Process "http://localhost:4280"
```

## Backend

The API uses integer IDs for products and product parts. Documents and pictures
can reference a product using `productId`, a product part using `partId`, both,
or neither. Deleting a product or part clears its attachment reference without
deleting the attachment.

Product operations:

| Method | Route                           | Behavior                                                                                           |
| ------ | ------------------------------- | -------------------------------------------------------------------------------------------------- |
| GET    | `/products/`, `/products/{id}`  | List or retrieve products with their parts.                                                        |
| POST   | `/products/`                    | Create a product from `Name`, `Description`, `Manufacturer`, `Designation`, and `ApplicationDate`. |
| PUT    | `/products/{id}`                | Update those product fields.                                                                       |
| POST   | `/products/{id}/parts/{partId}` | Associate an existing part; duplicates return 409.                                                 |
| DELETE | `/products/{id}`                | Delete the product and keep its parts.                                                             |

ProductPart API operations:

| Method | Route | Behavior |
| ------ | ----- | -------- |
| GET | `/api/product-parts` | List product parts. |
| GET | `/api/product-parts/{id}` | Retrieve a product part. |
| POST | `/api/product-parts` | Create a product part. |
| PUT | `/api/product-parts/{id}` | Update a product part. |
| DELETE | `/api/product-parts/{id}` | Delete a part and its links, keeping the products. |
| GET | `/api/product-parts/{id}/products` | List products using the part, or return 404 if the part does not exist. |
| PUT | `/api/product-parts/{id}/products/{productId}` | Link an existing product and part; repeating the request succeeds without adding a duplicate. |
| DELETE | `/api/product-parts/{id}/products/{productId}` | Unlink an existing product and part; repeating the request succeeds. |

Link and unlink requests return 404 if either the product or the part does not exist. Create and update requests use the same fields as products: `name`, `description`, `manufacturer`, `designation`, and `applicationDate`.

Documents and pictures use `/documents` and `/pictures`. Each provides GET list,
GET `/{id}`, GET `/{id}/content`, GET `/{id}/thumbnail`, PUT `/{id}`, DELETE
`/{id}`, and POST `/upload-base64` and `/upload-multipart`. Uploads and updates
accept optional `productId` and `partId`; supply both to associate the same
attachment with both entities. Document uploads support PDF, UTF-8 text, and DOCX;
picture uploads support JPEG and PNG. Uploads are limited to 10 MB. Document
thumbnails are PNG; picture thumbnails match their JPEG or PNG format. Deleting
an attachment also deletes its stored original and thumbnail.

List a part's attachments at `/api/product-parts/{id}/documents` and
`/api/product-parts/{id}/pictures`. Product-specific attachment routes are under
`/api/products/{id}/documents` and `/api/products/{id}/pictures` (the legacy
`/products/{id}` prefix is also supported). The existing copied product-approval
routes are not enabled because approvals currently have no product association.

```powershell
dotnet build
dotnet ef database update --project src\QualityPilot.Infrastructure\QualityPilot.Infrastructure.csproj --startup-project src\QualityPilot.Api\QualityPilot.Api.csproj --context ApplicationDbContext
```

For subsequent schema changes, add a new migration before updating the database:

```powershell
dotnet ef migrations add MigrationName --project src\QualityPilot.Infrastructure\QualityPilot.Infrastructure.csproj --startup-project src\QualityPilot.Api\QualityPilot.Api.csproj --context ApplicationDbContext
```



## Frontend

Create fronted project 

npm create vite@latest frontend -- --template react-ts --no-interactive 2>&1 | Select -Last 5; cd frontend; npm install 2>&1 | Select -Last 3; npm i -D @azure/static-web-apps-cli 2>&1 | Select -Last 3; Get-ChildItem -Name; Get-Content vite.config.ts; Get-Content package.json


Automated and manual tests, results, coverage and known limitations are in
[`TESTING.md`](TESTING.md). To run the automated tests and all other checks:

```bash
npm run check
```

## Backend 

Test for the backend are using XUnit 
Test are started inside VisualStudio and xxx

## Deployment

The site is deployed to **Azue** automatically with **GitHub Actions**.

| Workflow                      | When it runs               | What it does                                              |
| ----------------------------- | -------------------------- | --------------------------------------------------------- |
| `.github/workflows/ci.yml`    | On every pull request      | Lint, formatting, tests and build. Must be green to merge |
| `.github/workflows/azure.yml` | This delploy app to Azure` | Runs from solution explorer api publish, select azure     |
### Database
#### Tables

```sql
Product
Id int IDENTITY(1,1) NOT NULL,
Name nvarchar (200) NOT NULL,
Description nvarchar (max) NOT NULL,
Manufacturer nvarchar (max) NOT NULL,
Designation nvarchar(max) NOT NULL,
ApplicationDate datetime2 (7) NOT NULL,
```

```sql
Parts
Id int IDENTITY(1,1) NOT NULL,
Name nvarchar (200) NOT NULL,
Description nvarchar (max) NOT NULL,
Manufacturer nvarchar (max) NOT NULL,
Designation nvarchar(max) NOT NULL,
ApplicationDate datetime2 (7) NOT NULL,
```

```sql
UseApproval
Id int IDENTITY(1,1) NOT NULL,
AuditId uniqueidentifier NOT NULL,
PartId int NULL,
ApprovalTypeId int NOT NULL,
RowVersion rowversion NOT NULL,
Status nvarchar(50) NOT NULL,
CreatedAt datetime2 (7) NOT NULL,
ApprovedAt datetime2 (7) NOT NULL,
ApprovedBy nvarchar(200) NOT NULL,
Notes nvarchar (max) NOT NULL,
DocumentReference nvarchar(500) NOT NULL,
```

New approvals start with `Status = "Pending"`, `ApprovedBy = ""`, and `CreatedAt` and `ApprovedAt` set by the server to the same UTC time. On a transition to `Ok`, the managed API sets `ApprovedBy` from the Static Web Apps identity and records the confirmation time. The API accepts `Stop`, `Pending`, and `Ok` (case-insensitive). `CreatedAt` is immutable; `ApprovedAt` and `ApprovedBy` retain the latest confirmation if the status later leaves `Ok`.

Create via `POST /api/approvals` with `partId`, `approvalTypeId`, `notes`, `documentReference`, and an optional `reason`. Update via `PUT /api/approvals/{id}` with `approvalTypeId`, `status`, `notes`, `documentReference`, and optional `reason`. The part and approval type are fixed for an approval; the server controls identity and timestamps. The standalone API rejects approval and approval-type writes. `GET /api/approvals/parts/{partId}/history` returns creation and status-change events for that shared part, including events for deleted approvals. A concurrent change can return 409 and must be reloaded before retrying.

**Historical implementation notes (superseded by the managed API descriptions below):** `ApprovalSequence` and the sequence and part-snapshot storage mappings were initially building blocks only. The stored sequence captures step definitions, statuses, and permanent lock with a SQL Server rowversion. The snapshot schema stores part details and independent copies of document and picture content, associated with the same part and submission as the sequence. The unexposed `PartSubmissionService` reads the part and its attachments and saves the snapshot, sequence, and authenticated submission audit in a serializable transaction; it accepts configured step definitions and currently rejects a second submission for the same part. The unexposed `ApprovalDecisionService` uses the captured sequence's reviewer roles and order, an expected rowversion, and a single save for the changed state and decision audit entries, including any downstream resets. Its administrator-only correction operation changes just the selected status and marks the audit entry as a correction; later statuses and the permanent lock remain unchanged, and the part is usable only if all steps are `Ok`. This operation has no API or UI. Both services require a trusted caller to supply identity and roles, and neither is registered or called by an endpoint.

The storage model marks the current approval sequence and enforces at most one current sequence per part; review and correction services reject historical sequences. The unexposed `PartDraftSubmissionService` can atomically apply an unlocked draft using trusted approval settings and roles, checking both concurrency tokens and the live snapshot under the part lock. It retains the old submission, creates a pending successor, snapshot and linked audit, and consumes the saved draft. Draft-added files become new part attachments; excluded baseline files are unlinked from the part but retained, including any product association. A draft exclusion and addition are not recorded as a replacement relationship. The unexposed `LockedPartChangeService` accepts trusted administrator identity and an expected rowversion, and saves changed part metadata, a pending successor with its permanent lock, a new snapshot and an audit linked to the preceding submission in one transaction. Historical statuses and snapshots are retained. Unchanged data creates no new version. These services are not registered or called by an endpoint; locked-part attachment changes are not handled. The current-version migration refuses ambiguous duplicate existing sequences; rollback migrations refuse to discard version or part-change audit links.

The intended workflow allows a user to save a **separate draft** after Apply and before Applied is approved, while review continues against the unchanged submitted snapshot. `PartDraftService` saves separate metadata and additions of already processed documents or pictures with a shared draft rowversion and the current submission identifier. Editors and administrators can edit the name and notes, replace processed file content, or remove an attachment added to the draft, or mark a submitted attachment as excluded and restore it, while the part is unlocked. Replacing draft content retains the attachment's identity, kind, name and notes. Exclusion is a draft marker only: it never removes a submitted or live attachment. The service takes the part lock, creates no audit entry, and leaves the submitted version and live part unchanged. Its read returns the saved metadata, additions, exclusion markers and original submitted snapshot, and indicates whether the associated submission is still current. It also previews retained baseline attachments separately from draft additions, matching exclusions by attachment kind and source identifier. This preview does not apply the draft. The complete baseline and additions are loaded into memory. The managed API validates and processes originals as described below; its managed-host behavior still requires verification. Once the part locks, the saved draft remains readable but this service will not change it; it does not apply or discard drafts. Only one shared draft per part is supported, and a draft from a superseded submission cannot be silently overwritten. Atomic replacement of a submitted baseline attachment with a replacement relationship, conflict resolution, and integration with existing edit paths are not implemented. The current live-data comparison described below is a temporary fail-closed safeguard, not a substitute for complete draft isolation.

The unexposed `PartUsabilityService` accepts trusted reader, editor, approver or admin roles and checks the current sequence and submitted snapshot under the part lock. A never-submitted part is not usable; all required statuses must be `Ok`, and missing or inconsistent data raises an error. This is a point-in-time read, not an authorization to use the part later: consuming operations must coordinate their own checks with every mutation path. Snapshot comparison loads attachment contents into memory.

Both local API hosts support an optional `Workflow:FreezeLegacyWrites` setting (environment variable `Workflow__FreezeLegacyWrites`). When set to `true`, the freeze rejects HTTP methods other than GET, HEAD and OPTIONS with HTTP 503; this also blocks product, approval and other unrelated writes. In the managed Functions host, authentication and role checks run first and may instead reject a request with HTTP 401 or 403. The setting is off when absent, and invalid values prevent startup. The freeze is a temporary operational safeguard, not per-part workflow enforcement or authentication. It must be configured separately on every running API host, does not stop in-flight requests or direct database writes, and does not secure an independently deployed old API. No deployment or configuration changes have been made.

`Workflow:ProtectLegacyPartMetadata` (environment variable `Workflow__ProtectLegacyPartMetadata`) is required by both hosts: absent means enabled, while false or invalid values prevent startup. The legacy `PUT /api/product-parts/{id}` acquires the shared SQL Server part lock in a serializable transaction and returns HTTP 409 if any submission exists, even before approval and for an administrator. Unsubmitted parts can still be updated. The `ApprovalSequences` schema must exist or requests fail closed. Rebuild and restart every host; independently deployed old hosts and direct SQL can still bypass this guard. Commit ambiguity after transient database failure is not verified.

`Workflow:ProtectLegacyPartDeletion` is required by both hosts: absent means enabled, while false or invalid values prevent startup. `DELETE /api/product-parts/{id}` takes the same SQL Server part lock and returns HTTP 409 for any submitted part. Unsubmitted parts retain the existing deletion behavior. The `ApprovalSequences` schema must exist; database errors fail the request. If a retry follows an uncertain deletion and the part is missing, the outcome is reported as uncertain. Rebuild and restart both hosts; direct SQL and independently deployed old hosts remain outside the guard.

`Workflow:ProtectLegacyPartProductLinks` is required by both hosts: absent means enabled, while false or invalid values prevent startup. Direct PUT and DELETE requests to `/api/product-parts/{id}/products/{productId}` acquire the SQL Server part lock. A submitted part can be linked only if exactly one current submission exists and its retained snapshot matches the live part and attachments; otherwise the request returns HTTP 409. Submitted parts cannot be unlinked, including no-ops. Linking shares the same part and current approval sequence across products. Unsubmitted links retain their existing idempotent behavior. The workflow schema must exist, and both hosts must be rebuilt and restarted. Direct SQL and independently deployed old hosts remain outside the guard; commit ambiguity remains unverified.

`Workflow:ProtectLegacyProductDeletion` is required by both hosts: absent means enabled, while false or invalid values prevent startup. Deleting a product returns HTTP 409 if any linked part, or any part associated with a picture or document belonging to the product, has a submission. It uses serializable relationship reads and ordered part locks until commit; concurrent operations can encounter contention or deadlocks and should surface failures. Unsubmitted and standalone associations retain existing deletion behavior. A retry after an uncertain commit reports an uncertain outcome if the product is gone. Rebuild and restart both hosts; direct service calls, SQL and independently deployed old hosts remain outside the guard.

`Workflow:ProtectLegacyAttachments` is required by both hosts: absent means enabled, while false or invalid values prevent startup. Picture/document mutations wired through `LegacyAttachmentProtectionService`, including product-scoped uploads, acquire the SQL Server lock for the caller-observed and target part and return HTTP 409 if either part has a submission. A missing part returns HTTP 404; updates and deletes return HTTP 409 if its owner changed. Reads remain allowed and upload processing occurs before database mutation. Rebuild and restart both hosts with the workflow schema. Direct SQL and independently deployed old hosts are not protected.

New submissions supplying an `expectedContentToken` require attachment protection on the submitting host. They also query upload reservations and require local migrations `20261215000000_AddPartUploadReservations` and `20261215010000_AddUploadReservationCompletion`; neither has been applied to Azure. Matching replays remain available, and requests without the token retain their earlier behavior. Owner-only editor/admin APIs can list a bounded page of reservations for a known part, or read, reserve, cancel and complete a known reservation ID. The opt-in frontend recovery panel can browse this point-in-time listing and explicitly restore discovered IDs to browser storage; it does not establish a complete inventory or automatically block uploads. Completion atomically inserts a part-owned attachment and retains its identifier and fingerprint; the frontend may use it behind the default-off `VITE_RESERVED_UPLOADS=true` pilot flag. The global write freeze blocks reservation writes and completion. A missing or pending status cannot prove a delayed operation has stopped, and a completed status does not establish that the attachment is still unchanged. Cancelling a reservation does not fence legacy uploads. The local configuration check does not verify other hosts or resolve an earlier legacy upload whose outcome is uncertain; a rejected late upload can still leave an intended attachment out of the submission. The submission UI remains disabled. See the Functions and frontend READMEs for completion, recovery and replay limitations.

The optional `Workflow:SinglePendingUploadReservation` setting defaults to false. When enabled on every reservation-writing host, the part lock prevents a new reservation while any owner's reservation for that part is pending. Participating hosts also reject part metadata updates, deletion of the part or an affecting product, direct product link or unlink requests, and legacy attachment mutations affecting the part, independently of the submitted-part guards. Reserved completion remains available. If another mutation commits first, a delayed reservation can still succeed against the changed part. A delayed legacy upload can succeed after the reservation becomes terminal. The setting does not fence requests that have not arrived, other hosts without the setting, legacy uploads, or direct SQL. A rejected ID must still be cancelled to fence a delayed retry; other owners cannot cancel someone else's reservation. See the Functions README before enabling this pilot-only safeguard.

The managed Functions host exposes `GET /api/workflow/parts/{partId}/usable`, a fail-closed point-in-time check for any permitted reader/editor/approver/admin role. It requires a current submission, verifies all required statuses, and compares live metadata and attachment contents with the submitted snapshot under the shared SQL lock. It returns HTTP 409 on drift or an inconsistent submission and returns `{ isUsable: false }` for a never-submitted part. This is a check, not a consumption transaction: an actual consuming operation must call the service in the same mutation boundary and hold the lock while consuming state. The SQL test suite covers snapshot drift and unsubmitted behavior.

The read-only `GET /api/corrections/admin/parts/{partId}/audit` endpoint is separately controlled by `Workflow:EnablePartCorrectionAudit`, which defaults to false. When enabled in the secured managed API after migration `20261216000000_AddPartMetadataCorrections`, it requires a valid forwarded administrator identity and returns `Cache-Control: no-store`. It returns up to 50 entries in descending audit order, with actor, reason, UTC time, submission ID, before/after details and affected product IDs; supply the returned `nextBefore` as `?before=...` to read the next page. Retained entries remain accessible by their original part ID after deletion; an unknown ID returns an empty page. Missing schema or corrupt stored records cause errors. The continuation is not a frozen snapshot, so corrections committed between page requests may require a fresh first page. This endpoint does not write corrections. Do not expose a standalone Functions host that trusts client-supplied principal headers. A loopback-only Core Tools smoke test against an isolated disposable SQL database verified route registration, authorization behavior and audit reads; it does not establish real Static Web Apps authentication or Azure behavior. The migration and endpoint remain disabled in Azure and normal local settings.

The independently disabled `GET /api/corrections/admin/parts/{partId}/preparation` endpoint is controlled by `Workflow:EnablePartCorrectionPreparation` and requires an administrator and a valid forwarded identity. It returns saved metadata, linked product IDs and names, a content token, and the current submission ID and base64 rowversion (both null for an unsubmitted part); a missing part returns 404. The read uses the existing part lock and a serializable transaction, and responds with `Cache-Control: no-store`. It is only a point-in-time baseline, not a reservation, proof of approval or permission to write: any eventual correction must recheck the token, version and exact product IDs atomically. Operations that bypass the shared lock or direct SQL are not protected. Pending uploads, drafts, change requests and content drift may still prevent a correction; this endpoint does not assert eligibility. The preparation read was exercised through the loopback Functions host and a disposable SQL database, but real managed-host or Azure authentication remains unverified. No correction write API or frontend control is enabled by this setting in normal local settings or Azure.

The experimental `PUT /api/corrections/admin/parts/{partId}/operations/{operationId}` API is controlled independently by `Workflow:EnablePartCorrectionWrites`, which defaults to false. Enabling it requires `Workflow:RecognizeAuditedPartCorrections=true` on that host; this local check cannot verify other hosts. The global write freeze blocks this operation. A trusted administrator supplies a non-empty operation GUID and a JSON object with `details` (all five part metadata fields), `expectedContentToken`, `expectedSubmissionId`, `expectedRowVersion`, `expectedProductIds`, `reason`, and `acknowledgeUnreviewedDetails: true`. All fields are required; the submission ID and base64 rowversion are explicitly null for an unsubmitted part. The exact product IDs from preparation confirm the shared-part scope. Responses use `Cache-Control: no-store`; stale baseline and operation-ID mismatch return 409. It updates the shared part, not a copy. The service and migration `20261216000000_AddPartMetadataCorrections` atomically record the before/after details and identity while preserving the original approval sequence and snapshot. Existing approvals do not establish that the corrected details were reviewed. Creation, retry, auditing and acknowledgement were exercised against a disposable localhost SQL database through a loopback-only Functions host.

A successful response is `{ partId, operationId }`. The service binds the operation ID to the normalized details, baseline, product IDs, reason and full administrator identity; an identical retry returns the committed ID even if the part later changes or is deleted. A different request or identity conflicts. A failed or lost response can mean the operation committed or is still delayed; an absent audit entry does not fence a delayed write.

The experimental `POST /api/corrections/admin/parts/{partId}/operations/{operationId}/cancel` uses the original full JSON body and authenticated administrator identity and shares the same default-off write setting and global freeze. It returns `{ partId, operationId, status }`, where `committed` means the matching correction already committed and `cancelled` means a retained fence prevents that operation from committing on compatible hosts. Both operations serialize on the same SQL key, including an absent key; matching cancellation retries return the same outcome, and mismatched requests or identities conflict. If the cancellation response is lost, retry the same cancellation: do not infer an outcome from errors. Migration `20261216010000_AddPartCorrectionCancellations` is required for both writes and cancellation and cannot be rolled back while fences exist. Never delete fences or roll back to code that ignores them: delayed writes could then commit. All hosts capable of writing corrections must run fence-aware code before recovery is relied on; a single older host can bypass a fence. Disabling one endpoint or freezing one host is not a distributed fence. Direct SQL and database administrators can bypass or alter these records. The separately default-off browser recovery panel can retry or cancel a saved request and rechecks the outcome before explicit acknowledgement; it is not a correction editor. Cooperative tabs in the same storage partition use Web Locks for intent creation and removal, but different devices, older code and direct storage changes are not coordinated. Headless-browser tests verified same-tab recovery and cross-tab serialization using a loopback host and disposable SQL database; real Static Web Apps authentication and Azure behavior remain unverified.

`Workflow:RecognizeAuditedPartCorrections` defaults to false; when explicitly true, approval decisions, usability, linking and draft/locked-change checks accept only the latest correction's exact content token for the current submission, while still requiring the original snapshot. The migration must be applied first. All participating hosts must use consistent settings and code: a host with this setting off checks only the original snapshot and can mistakenly accept a later unaudited reversion to that original content. Never disable or roll back recognition after corrections exist without first preventing workflow operations or reconciling affected submissions. **Do not enable or expose correction writes in shared or production environments yet:** the frontend flow and local behavior are verified, but secured legacy access, actual Azure authentication, and migration rollout remain incomplete. Correction migrations and write settings were used only with a disposable localhost database and loopback host; no migration or correction endpoint has been enabled in Azure or normal local settings.

The managed Functions host exposes locked-change and change-request APIs: `POST /api/workflow/parts/{partId}/locked-change` is administrator-only and creates a pending successor; `POST /api/workflow/parts/{partId}/change-requests` allows an application role to request a change; `GET` lists or reads requests; and `POST /api/workflow/change-requests/{requestId}/review` allows approver or admin to accept/decline. Administrator-only `POST /api/workflow/change-requests/{requestId}/apply` commits the part change, snapshot, submission audit and `Applied` request status in one serializable transaction under the part lock. Request reads expose `appliedSubmissionId`, linked to the retained audit. No-op application leaves the request accepted; a separate later application of an applied request returns a conflict. After a response is lost, read the request and its linked submission rather than automatically retrying a different change. Migration `20261214220000_LinkAppliedPartChangeRequests` adds this link and refuses rollback if applied records exist. Local disposable SQL tests cover no-op, rollback, competing calls and audit linkage; Azure deployment and HTTP route behavior remain unverified.

The managed Functions host exposes draft and initial workflow APIs. The draft routes are `GET/PUT /api/workflow/parts/{partId}/draft`, `POST /api/workflow/parts/{partId}/draft/attachments`, `PUT /api/workflow/parts/{partId}/draft/attachments/{attachmentId}/{operation}`, `DELETE /api/workflow/parts/{partId}/draft/attachments/{attachmentId}`, `PUT /api/workflow/parts/{partId}/draft/baseline/{kind}/{sourceId}`, and `POST /api/workflow/parts/{partId}/draft/submit`. Save/read and attachment operations require the existing trusted editor/admin boundary. Attachment additions and content replacements accept a base64 original, reject caller-provided thumbnails and generate thumbnails using the existing server-side processors. The bounded JSON body and processors enforce request and file size limits; PDF and image processing still requires verification on Azure. Baseline exclusion is separate from attachment deletion, and submission atomically applies metadata, additions and exclusions while retaining historical snapshots. The routes still require a configured disposable database and do not expose draft UI.

The managed Functions host now exposes an initial workflow API: `POST /api/workflow/parts/{partId}/submit`, `GET /api/workflow/submissions/{submissionId}`, `POST /api/workflow/submissions/{submissionId}/decide`, and `POST /api/workflow/submissions/{submissionId}/correction`. Initial submission uses the fixed ordered Applied, Technical and Environmental steps; editor or admin may submit, approver or admin may decide, and admin only may correct. Administrator corrections change only the selected step without enforcing sequence order or resetting later steps; each actual change is audited. Setting a locking step to `Ok` still locks the part permanently. Corrections can set `Ok` even when the live part differs from its submitted snapshot: the submission status alone must not be used as proof that the live part is approved. The standalone API does not expose these workflow mutations. Decisions and corrections require `rowVersion` as base64 containing eight SQL bytes, `stepKey`, `status`, and optional `reason`; authorization, current-submission and concurrency checks remain in force. Static Web Apps and the Functions middleware must remain consistent. Live database-backed route behavior still requires a configured disposable or production-safe database; the host may return a database or 500-class error if no database is reachable. These routes are not complete until remaining mutation paths use the workflow boundary and change requests, draft application and administrator change endpoints are exposed and tested.

Submission, decision, draft-save and locked-part change transactions acquire an update lock on the part row before reading workflow state, retaining it until commit or rollback. Before an ordinary decision to `Ok`, or a locked-part data change, the service compares live part details and attachment metadata and bytes with the current snapshot inside a serializable transaction; drift or missing data is rejected. Administrator corrections bypass that snapshot check; the separate usability service still verifies the snapshot and reports an error on drift. This is not permanent protection: most existing mutation paths do not participate in the boundary, attachment and association writes are not guarded after commit, and a live part can still diverge after approval. The opt-in localhost SQL test covers lock contention, separate draft metadata and attachment additions and exclusions, review and locking with a preserved draft, copied files, role and rowversion checks, stale snapshot rejection, an administrator metadata change, retained statuses and snapshots, and rollback after an injected failure. Commit-ambiguity retry behavior remains unverified. The part page shows retained workflow submission and decision audit entries separately below legacy approval history; the two audit tables are read separately and are not a transactional snapshot. The SQL test runs only when `QUALITYPILOT_TEST_SQL_CONNECTION` points to the explicitly named disposable localhost test database; it applies migrations and writes test data. Migrations `20261214120000_AddApprovalSequences`, `20261214130000_AddPartSubmissionSnapshots`, `20261214140000_AddPartSubmissionAudits`, `20261214150000_AddApprovalDecisionAudits`, `20261214160000_AddApprovalCorrectionMarker`, `20261214170000_AddCurrentApprovalVersion`, `20261214180000_AddPartChangeAuditLink`, `20261214190000_AddPartMetadataDrafts`, `20261214200000_AddPartDraftAttachments`, and `20261214210000_AddDraftAttachmentRemovals` have not been applied to the demo database. The existing API does not enforce an ordered Applied, Technical, Environmental sequence or lock parts and attachments after approval. Integrated resubmission, administrator part-change handling, change requests, and enforcement of part usability in consuming operations are not implemented. Do not rely on the current API to enforce those rules.

History is append-only through the application, not tamper-proof against database administrators or other SQL writers. The configured demo SQL account has administrative access; use a least-privilege account and independently protected audit storage for stronger guarantees. Do not trust the forwarded identity header on a directly exposed backend. The old deployed App Service must be stopped or independently secured before relying on audit attribution. The migration cannot reconstruct prior history or part associations; legacy approvals without a part must be recreated before updating. No deployment has been run as part of this change.

```sql
ApprovalType
Id int IDENTITY(1,1) NOT NULL,
ApprovalName nvarchar (max) NOT NULL,
Notes nvarchar (max) NOT NULL,
```

## More documentation

| File                                                     | What it is                                                                |
| -------------------------------------------------------- | ------------------------------------------------------------------------- |
| [`docs/LOGIN.md`](docs/LOGIN.md)                         | What the simulated login does, the checkout gate and student verification |
| [`docs/BRANCH_PROTECTION.md`](docs/BRANCH_PROTECTION.md) | Protect `main` and require a specific reviewer                            |
| [`TESTING.md`](TESTING.md)                               | Automated and manual tests, results, coverage and known limitations       |
| [AGENTS.md](AGENTS.md)                                   | Instructions for coding agents when they help in this repo                |
