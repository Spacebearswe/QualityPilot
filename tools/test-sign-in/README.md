# Test-app invitation landing page

This static page is for testing Static Web Apps role invitations on the separate test app. It has no application API and the deployed route configuration returns 404 for `/api*`. The manual workflow replaces the test app's production frontend, so confirm that the current test-app production content is disposable and recoverable before running it. Do not run the original production cutover workflow.

## Before enabling the deployment

1. In Azure, open the separate test Static Web App and verify its production hostname is `lemon-coast-06d18dd10.5.azurestaticapps.net`.
2. In GitHub, create the `test-invitation` environment. Configure a required reviewer and add an **environment secret** named `TEST_SWA_DEPLOYMENT_TOKEN` containing the deployment token copied from that test app. Do not use the repository preview token or the original production token. Never print or commit the token.
3. Confirm that the test app's database settings cannot connect to the real production database. The static deployment has no API, but the workflow cannot inspect Azure settings or remove a previously deployed Functions backend.
4. Review and merge this workflow to `master`. It only runs on `workflow_dispatch`; merging it does not deploy the site.

## Run the workflow

1. In GitHub Actions, choose **Test app invitation landing page** and run it from `master`.
2. Enter `DEPLOY-TEST-INVITATION` and the exact test hostname requested by the workflow. The GitHub environment reviewer must approve the deployment.
3. Check that the workflow reports the expected test URL and verifies `/` is 200, Microsoft sign-in is 302, GitHub sign-in is 404, and `/api` routes are 404. If it reports a different host or failed checks, stop and investigate; do not run it again against another token.
4. In Azure Role Management, create a fresh Microsoft Entra ID invitation with the `admin` role for the test app's production domain and accept it. Sign in on that domain and check `/.auth/me` for the expected role. A PR preview is removed when its PR closes; role propagation to a separate preview is not verified by this workflow.

The preview app and the test app are publicly reachable. Do not put credentials, invitation links, or deployment tokens in PR comments or logs. This workflow does not modify the original production Static Web App or its database.

To test the managed API on the same test app after accepting an invitation, follow the separate [test managed API deployment instructions](../test-managed-api/README.md).
