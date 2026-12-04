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

Open `http://localhost:4280`. Alternatively, `npm run dev` serves the frontend on `http://localhost:5173` and proxies `/api` to the same API.

## Checks and tests

From the frontend directory, run `npm run check` for lint, formatting, tests, and a production build. Use `npm test` for watch mode, `npm run test:run` for a single test run, or `npm run format` to format TypeScript files. Tests use Vitest and React Testing Library with mocked API requests; no backend is needed.
