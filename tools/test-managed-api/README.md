# Test app managed API deployment

The manual **Test app managed API deployment** workflow replaces the separate test Static Web App's production frontend and managed API with the reviewed `master` release. It does not target the original production app. It shares the `test-invitation` GitHub environment and deployment queue with the test invitation landing page workflow. Merging this workflow does not deploy anything.

## Before running

1. In Azure, verify that the separate test Static Web App has the production hostname `lemon-coast-06d18dd10.5.azurestaticapps.net`. Confirm its existing production content is disposable or recoverable: the deployment replaces the invitation landing page. The previously accepted Static Web Apps role invitation is managed by Azure, not by the page.
2. In GitHub, verify that the `test-invitation` environment has a required reviewer and that its environment secret `TEST_SWA_DEPLOYMENT_TOKEN` contains the deployment token copied from that exact test app, not the original production app. Configure appropriate access restrictions. The workflow cannot identify the app from the token before deployment: it checks the returned URL only **after** deployment, which cannot undo a deployment to the wrong app. The hostname input is an operator confirmation, not technical proof of the token target.
3. In Azure, inspect the test app's **production** environment settings and verify `ConnectionStrings__DefaultConnection` points to a disposable test database, cannot access the real production database, and has the required schema and network access. The workflow's database confirmation is an operator acknowledgement, not an automated verification. API calls can modify test data. Never put connection strings, tokens, invitation links or credentials in inputs, logs or repository files.
4. Review and merge this workflow to `master`; GitHub requires a manual workflow to be on the default branch before it can be dispatched. Record the full commit SHA of the reviewed `master` release and make sure the application and API content is the intended test candidate.

## Run and verify

1. Under GitHub Actions, choose **Test app managed API deployment**, select `master`, and enter:
   - `release_sha`: the full lowercase SHA of the reviewed `master` commit selected for this run.
   - `confirmation`: `DEPLOY-TEST-MANAGED-API`.
   - `target_hostname`: `lemon-coast-06d18dd10.5.azurestaticapps.net`.
   - `database_confirmation`: `TEST-DATABASE-ISOLATED`, only after the database settings have been verified.
2. Approve the `test-invitation` deployment when prompted. The workflow builds the frontend with a same-origin API, publishes the managed Functions, excludes copied application settings and the large native debug-symbol file, checks artifacts and deploys. It checks the returned URL and anonymous authorization responses. Stop and investigate any failed check or unexpected target; a failed check after upload does not reverse the deployment.
3. Open the test app, sign in with the invited Microsoft account, and check `/.auth/me` for the expected role. With the admin account, open the app and read products and parts to verify the API starts and reaches the test database. Use only disposable test data. Do not share the identity response.
4. Test accounts with `reader`, `editor` and `approver` roles, plus an authenticated account without a custom role. Verify reads and permitted writes succeed and denied writes fail for each role; approval writes should be limited to `approver` and `admin`. Never assign `reserved_no_api_access`. Test attachments and thumbnails, including PDF and image files, and inspect Azure logs if requests fail. These authenticated and database checks are not performed by the workflow.
5. The workflow checks anonymous denial but cannot prove API startup, database isolation, authorized role behavior or native library compatibility. Record the tested release and results before considering the separate production cutover. The legacy App Service remains independently reachable until stopped or secured; this workflow does not alter it.

To restore the test invitation landing page, run the separate **Test app invitation landing page** workflow after confirming its target and contents. Its empty API location does not guarantee removal of a previously deployed Functions backend; its route rules deny `/api*`. Neither workflow restores database changes.
