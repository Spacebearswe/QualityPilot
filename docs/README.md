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
ApprovalType int NOT NULL,
ApprovedAt datetime2 (7) NOT NULL,
ApprovedBy nvarchar (max) NOT NULL,
Notes nvarchar (max) NOT NULL,
DocumentReference nvarchar(max) NOT NULL,
```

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
