# Temporary .NET 8 pilot preview

This branch is an isolated experiment, not a production release. .NET 8 and EF Core 8 reached end of support on November 10, 2026 and no longer receive security fixes. Do not merge this branch or use it for production or real customer data. Plan the return to a supported .NET runtime. The legacy App Service API remains independently reachable and is not protected by this preview's rules.

## Before opening or approving the pull request

1. In Azure, confirm the separate test Static Web App's production hostname is `lemon-coast-06d18dd10.5.azurestaticapps.net`. The pilot creates a public pull-request preview, not a deployment to this app's production hostname. Ensure a preview slot is available; do not close existing previews without reviewing their cleanup and impact.
2. Verify that the GitHub environment `test-invitation` has an appropriate required reviewer and that its `TEST_SWA_DEPLOYMENT_TOKEN` secret was copied from that exact test app, not the original production app. The workflow cannot verify the token target before upload; its URL check happens after upload and cannot undo a wrong deployment. Do not put tokens in logs or source files.
3. Confirm that settings inherited by the preview, including `ConnectionStrings__DefaultConnection`, point only to a disposable database with test data and cannot access production data. Check network access and schema compatibility. Preview APIs can modify data. The `SWA_PREVIEW_DATABASE_ISOLATED=true` repository variable is an operator acknowledgement, not an isolation test. Do not expose credentials in GitHub or logs.
4. Open a pull request from `pilot/net8-managed-api` to `master`; do not merge it. The protected `test-invitation` environment requires approval before the pilot job can deploy. Verify the token and inherited database settings again before approving. The normal preview and legacy test-site workflows are excluded for this branch. Closing the PR invokes the protected cleanup job, which can also require approval.

## Verify after deployment

1. Confirm the reported URL is the test app's PR-specific preview. The workflow checks the frontend and anonymous denials; neither proves Functions startup, database access, native dependencies or authenticated permissions. Stop if any check fails or the URL is unexpected.
2. Sign in with an invited Microsoft account, inspect `/.auth/me` privately, and verify role propagation to the preview; this has not yet been established. With `admin`, read products and parts against the disposable database. Do not share identity details.
3. With separate `reader`, `editor`, `approver`, `admin`, and authenticated-without-custom-role accounts, test permitted and forbidden reads and writes. Approval writes should be restricted to `approver` and `admin`; general writes to `editor` and `admin`. Never assign `reserved_no_api_access`. Use only disposable test records.
4. Test picture and document uploads, downloads and image, text, DOCX and PDF thumbnails. Check host logs when failures occur. Verify EF Core 8 behavior against the actual test schema; compilation does not prove SQL compatibility.
5. Record results and the tested commit. If deployment or validation fails, investigate before retrying or making any production decision. Do not switch production or assume its old API is protected.

The pilot retargets the complete project graph and replaces EF Core 10 with 8.0.34. The legacy API's development-only OpenAPI endpoint uses Swashbuckle at `/openapi/v1.json`; document contents may differ from the .NET 10 generator. Functions do not start the legacy web host. The test preview is not a permanent replacement for the protected production-hostname test workflow in PR #38.
