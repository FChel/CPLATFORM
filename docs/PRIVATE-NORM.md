# Private NORM publishing

| Developer | Automatic deployment branch | Website through the web tunnel | SQL database |
| --- | --- | --- | --- |
| Steve | `dev/steve` | http://steve.localhost:18085/DevLogin.aspx | `NORM_DEV_STEVE` |
| Nirmit | `dev/nirmit` | http://nirmit.localhost:18083/DevLogin.aspx | `NORM_DEV_NIRMIT` |

Use your assigned branch. Pushing to it starts **Deploy private NORM** in [Actions](https://github.com/FChel/CPLATFORM/actions). Only the assigned GitHub account and FChel can publish. WARATAH must be running. The website may briefly restart during your deployment. Test through your existing private tunnel with your own DEV web key.

## First checkout

Use your own name in the commands below. If you have an existing local branch or work in progress, preserve it first. For a clean checkout with no local DEV branch, use the following.

```powershell
git fetch origin
git switch --track origin/dev/steve
```

For an existing local `dev/steve` with committed changes, first merge `origin/dev/steve` into it to pick up the workflow. Resolve any conflicts. Never force-push or reset an existing branch. Nirmit uses `dev/nirmit` in the same commands. A push must include the private workflow and packaging script.

## Testing a change that may go to UAT

Start a feature branch from the latest `origin/uat`. Commit your changes there. Merge that branch into your up-to-date private deployment branch and push the private branch. The following example assumes the work is already committed on `steve/my-change`.

```powershell
git switch dev/steve
git pull --ff-only origin dev/steve
git merge steve/my-change
git push origin dev/steve
```

Watch **Deploy private NORM** and wait for the publish job to succeed. Open the private site, refresh and check the DEV label. A local commit alone does not publish. Push a revert to the private branch to undo a release. To retry the same branch tip after starting WARATAH, use **Re-run all jobs**. For a new attempt after a newer commit, push the updated branch tip.

To publish shared work, open a separate pull request from your feature branch into `uat`. Keep the private workflow changes out of the shared pull request. Follow AGENTS.md, the SQL approval process and WARATAH validation for shared changes. Merging into `uat` triggers shared deployment.

## Scope

The package contains only approved NORM application paths and static assets. Website configuration, authentication and credentials remain on the server. Automatic deployment never runs migrations or copies data between databases. A changed SQL source tree stops deployment until the migration is reviewed, applied if needed and verified for that private database, and the private SQL record is updated. Changes to DLLs require separate review. Never change the shared baseline to fix a private deployment.

Use the private SQL credentials for your own site. Your personal AWS and shared SQL access are separate. The private sites use the same physical server, so only deploy trusted code and avoid load testing while others are using WARATAH.
