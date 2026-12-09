# QualityPilot frontend

The React, TypeScript, and Material UI frontend lists products and lets you create, edit, and delete them using the backend's `/api/products` endpoints. Create and edit open a form beside the list, or below it on smaller screens. Application dates are displayed in the browser's local time.

Select a product to open its Parts page (`/products/:productId/parts`). It works like the Products page, and every part created there is linked to that product through `/api/products/{productId}/parts`; edit and delete use `/api/product-parts/{id}`. Routing uses `react-router`; the static web app config already falls back to `index.html`.

Product and part name and application date are required. Description, manufacturer, and designation are optional; leading and trailing whitespace is removed before saving them.

## Source layout

- `src/pages`: page composition.
- `src/components`: shared layout and product UI, grouped by component.
- `src/hooks`: product data and editor state.
- `src/data`: API requests.
- `src/types`: shared domain types.
- `src/utils`: shared helpers, such as local date formatting.
- `src/theme`: Material UI theme, currently using the defaults.
- `src/test`: shared test setup; tests live beside the code they exercise.
- `src/App.tsx` and `src/main.tsx`: application entry points.

## Authentication and authorization

The frontend uses Static Web Apps' preconfigured Microsoft sign-in. In the Azure portal, open the Static Web App, select **Role management**, create an invitation for the Microsoft identity provider, and assign one or more custom roles: `reader`, `editor`, `approver`, or `admin`. The recipient must accept the invitation and sign in with the invited account. The Free plan limits the number of users with custom roles; see [Static Web Apps quotas](https://learn.microsoft.com/en-us/azure/static-web-apps/quotas). A signed-in account without an assigned role cannot use the app.

All four roles can read. `editor` and `admin` can modify products, parts and attachments; `approver` and `admin` can modify approvals and approval types. Multiple roles combine permissions. The policy uses `reserved_no_api_access` only to deny unsupported API requests: **never assign this reserved role to any user**. The UI hides product and part editing controls for other roles, but only the Static Web Apps API route rules enforce authorization. New GitHub logins are blocked; remove any existing GitHub role assignments if Microsoft-only access is required. See [authentication and authorization](https://learn.microsoft.com/en-us/azure/static-web-apps/authentication-authorization).

**Migration status:** The Static Web Apps workflow builds the frontend and managed Functions for pull-request previews. A separate manual workflow prepares production cutover and legacy rollback; automatic production deployment remains paused. Preview and managed production builds use same-origin `/api` requests. The current legacy App Service remains directly accessible until separately stopped or secured. See the [Functions preview, cutover and rollback instructions](../src/QualityPilot.Functions/README.md).

## Local development

Start the API from the repository root (and ensure its database is configured and available):

```powershell
dotnet run --project src\QualityPilot.Api --launch-profile http
```

In another terminal, start the Static Web Apps emulator:

```powershell
cd frontend
npm install
npm run swa
```

Open `http://localhost:4280` and use the emulator's sign-in page to choose a mock identity and add the desired custom role, for example `editor`. The emulator is for local testing only; its identities are not Azure invitations. The configured local backend is the **legacy API**, which has no independent authorization: never expose it publicly or treat emulator testing as evidence of Azure enforcement. Direct `npm run dev` on `http://localhost:5173` does not provide `/.auth/me`, so use the emulator for the authenticated app.

## Checks and tests

From the frontend directory, run `npm run check` for lint, formatting, tests, and a production build. Use `npm test` for watch mode, `npm run test:run` for a single test run, or `npm run format` to format TypeScript files. Tests use Vitest and React Testing Library with mocked API requests; no backend is needed.
