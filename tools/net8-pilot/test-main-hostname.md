# Deploy the .NET 8 demo to the test app's main hostname

This workflow deploys the frontend and managed Functions from the tested pilot commit `a64cdcdb7355a786657c7331782d2710b3d6bc3f` to the separate test Static Web App at `lemon-coast-06d18dd10.5.azurestaticapps.net`. It replaces the invitation landing page there. It does not merge the pilot or deploy the separate production app. It is an unsupported .NET 8 demo, not a production release; use only disposable, non-sensitive data.

## Before running

1. Review the workflow and add only it and this runbook to the default branch through the normal review process. GitHub only offers a manual workflow when its workflow file exists on the default branch. Do not merge the pilot branch to enable it. Changes to the demo after `a64cdcdb7355a786657c7331782d2710b3d6bc3f` require a separately reviewed change to the pinned commit.
2. In the Azure portal, confirm that the token in the protected GitHub environment `test-invitation` is `TEST_SWA_DEPLOYMENT_TOKEN` from the exact test Static Web App. The hostname input and URL check cannot establish where the token points before upload; a wrong token can overwrite another site before the check fails. The environment must have a required reviewer configured.
3. Check `ConnectionStrings__DefaultConnection` in the test app's **production environment**, not just the PR preview. Privately verify its server and database are the intended disposable test database and its schema is compatible. Do not reveal credentials. The current SQL administrator credential can access production databases on the same server; the test app is therefore not database-isolated. The acknowledgement in the workflow accepts this known demo risk; it does not mitigate it.
4. Review the other deployment workflows before running. In particular, `.github/workflows/azure-static-web-apps-lemon-coast-06d18dd10.yml` runs on pushes to `master` and may overwrite the test main site if its token targets this app. The manual landing-page workflow can also replace it. Coordinate or separately disable competing deployments with the owner's approval. The manual demo and landing-page workflows share a concurrency group, but the older automatic workflow does not.
5. The old App Service API remains independently reachable and is not protected by this deployment. Do not use this demo with real customer data or treat it as a production cutover.

## Deploy and verify

1. In GitHub Actions, select **Deploy .NET 8 test demo**, run it from `master`, and enter `DEPLOY-TEST-DEMO`, the exact test hostname, and `ACKNOWLEDGE-SQL-ADMIN-ACCESS` in the respective fields. Have the designated reviewer check the settings and approve the `test-invitation` environment. Do not paste secrets into workflow inputs.
2. Confirm the run succeeded and the returned URL is the main test hostname. The automated checks only cover frontend availability and anonymous routing. An unexpected URL is detected after deployment and must be investigated immediately.
3. Sign in directly on the main test hostname and check roles privately with `/.auth/me`. Verify anonymous and no-role users are denied; verify reader, editor, approver, and admin permissions with separate test accounts. The in-API role check depends on the platform-forwarded principal and is not an independent identity provider.
4. Check product reads and disposable writes, approval writes, and picture and document uploads and thumbnails against the test database. A sleeping database can make the first request slow or fail. Investigate failures rather than assuming an authorization or cold-start cause.
5. Record the run, commit, test results and outstanding risks. Confirm settings again before any later deployment.

## Restoring the landing page

The existing **Test app invitation landing page** manual workflow can replace the main demo site with the landing page after the target, token and settings are reviewed. It does not establish that an old managed API was deleted; verify the deployed routes and any retained backend before considering the rollback complete. The PR preview is separate; do not close it unless cleanup is intended.
