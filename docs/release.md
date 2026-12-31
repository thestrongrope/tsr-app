# Release process

How a change reaches production and the stores. Two things are released, each with its own trigger and tag:

| What | Reaches | Started by | Tag |
|---|---|---|---|
| **The server side**: the API, the workers, the static site and the web app (`app.thestrongrope.com`) | production, through Dokploy | a merge of `develop` into `main` | `v<major>.<minor>.<patch>`, for example `v0.15.9` |
| **The member app** for iOS and Android | TestFlight and Play's internal track, then the stores by hand | a tag on a commit of `main` | `app-v<version>`, the version line of `hosts/app/pubspec.yaml`, for example `app-v2.0.0+27` |

How the stack is set up, its settings and the rollback: `docs/deployment.md`. What each release carried: `docs/status.md`,
"Releases". Branches: `CLAUDE.md`, "Branches".

**Who decides.** A release PR is merged, a tag is pushed, a build is submitted and a store release is published only on the
owner's word, each time. An agent prepares, checks and reports; it does not decide.

## A server release

1. **Everything is on `develop`** by pull requests from feature branches.
2. **Check `develop` locally. No workflow runs the tests on a pull request** (the `images` workflow builds the images, and only
   when a Dockerfile, the stack file or the workflow itself changed), so this step is the gate:
   - `dotnet build TsrApp.slnx` with zero warnings;
   - `dotnet test hosts/api/tests`, `dotnet test hosts/site/tests`, `dotnet test shared/api/tests`, and the tests of every
     domain the release touches. `hosts/api/tests` pins the production stack file, the Dockerfiles and the servers'
     configuration files, so run it for a change to any of them, not only for C# changes;
   - `dotnet test db/tests` when a migration or SQL changed;
   - `flutter analyze hosts/app shared/app domains/platform/app` and the Flutter tests when the app changed.
   The commands: `docs/testing.md`.
3. **Open the release PR from `develop` to `main`**, titled `Release <version>: <what it carries>`. Its description lists what
   it carries (the feature PRs), any migration, any setting that must be set by hand before it, what was checked and what
   was not. The version is the next patch number unless the owner names a new minor. Codemagic analyses and tests the app on a
   PR into `main`, but not while it is a draft: keep it a draft until its content is settled, then mark it ready and read that
   check before the merge. A release with no app code needs no run: put `[skip ci]` in the branch's last commit message, never
   in the merge commit on `main`, which would stop the images and the deploy.
   **Start the security check** once the content is settled: `gh workflow run security.yml --ref develop`. GitHub starts it by
   itself only when the last commit does not say `[skip ci]`. It must pass before the merge; run it again when `develop`
   moves. What it checks, and what to do when it fails: `docs/deployment.md`, "The security check".
4. **The owner merges it.** The push to `main` starts `.github/workflows/images.yml`: it builds the seven images, publishes
   them to `ghcr.io/thestrongrope/tsr-app/<image>` as `latest` and `sha-<commit>`, and its job `deploy` then calls Dokploy's
   deploy hook. Dokploy pulls the new set and starts it; the `migrate` service applies new migrations before the API starts.
   A merge alone deploys nothing: the hook does, once every image is published.
5. **Tag `main`**: an annotated tag `v<version>` on the merge commit, with the PR's title as its message, pushed to the remote.
   Then publish a GitHub Release from that tag, so people outside the team see what each version changed:
   `gh release create v<version> --verify-tag --generate-notes --notes-start-tag v<the previous version>`.
   The notes are the titles of the merged pull requests. An `app-v*` tag gets no Release. Releases start with the
   first version after 0.15.12; older tags have none.
6. **Check production from outside, read-only**: `https://api.thestrongrope.com/health` and `/app-version`, the site's first
   page, the web app's first page, and whatever the release changed. Nothing that writes; no contract script, seed or reset
   ever runs against production.
7. **Record it** in `docs/status.md`, "Releases": the version, the date, `main`'s commit and what it carried. This is a pull
   request to `develop` like any other.

**A migration** is expand-then-contract and is never edited once applied (`CLAUDE.md`, rule 4). A release that removes or
changes a route or a field must wait until no supported app build calls it (rule 7).

**Rolling back**: set `TSR_IMAGE_TAG=sha-<commit of the last good main>` in Dokploy and deploy. It suits a fault in the code,
not a release that changed the stack file, and it does not undo a migration (`docs/deployment.md`, "Images built on GitHub").
Before going back to an image that does not know `event-calendar-import`, remove that name from `TSR_WORKERS` (on the owner's word): an unknown name stops every worker, push included.

## A member app release (iOS and Android)

1. **Raise the version** in `hosts/app/pubspec.yaml` (`<name>+<build>`; the build number only goes up) and rewrite
   `hosts/app/release_notes.json`, the "What's new" text of both stores (at most 500 characters, Google Play's limit;
   `hosts/app/test/release_notes_test.dart` checks it), in a pull request, and release it to `main` as above. The store
   builds are made from `main` only. Nothing checks that the notes were rewritten: a release that leaves them shows the
   last release's text.
2. **Tag that commit of `main`** `app-v<the version line>`, for example `app-v2.0.1+28`, and push the tag. Codemagic starts
   both release workflows (`codemagic.yaml`). `tools/store-build-ref-check.sh` refuses a tag that names another version or a
   commit that is not on `main`; a GitHub ruleset lets only administrators create `app-v*` tags. A build can also be started
   by hand in Codemagic on `main`.
3. **Each finished build is submitted for review by its workflow, and goes live when approved** (the owner's decision,
   19 Dec 2026): iOS to App Review with release after approval, Android as a production release at full rollout. So the
   tag, or a build started by hand, is the approval to release to members; there is no later stop. Each release workflow
   fails when the compiled app does not call `https://api.thestrongrope.com` (`tools/store-build-host-check.sh`).
4. **Android goes live on approval only while managed publishing is off** in Play Console (turned off 19 Dec 2026). With it
   on, an approved release waits for "Publish" there.
5. **Still by hand in each console**: a new questionnaire or declaration, screenshots, the store description, and
   withdrawing a submission.
6. **Only after a build is live in its store**, raise `minimumBuild` or `recommendedBuild` and add the release entry in
   `domains/platform/app_versions.json`, then make a server release: the catalog is part of the API image. Raising it
   earlier shows reviewers and members an update that the store does not carry yet (the file's own comment says why).
   **Each note says who it is for** (`for`; the words are in the file's comment): builds after 2.1.0 ask a signed-in member to
   update only when a note is for them. Propose the audience with the wording, and get both approved together. A small
   change that need not interrupt anyone is `list-only`.
7. **The WhatsApp announcement**, sent by the owner only once the build is live in both stores and the catalog is on
   production. It is the release's notes in a fixed frame: fill the version and copy the bullets (each note's text) word for word from the
   newest entry of `releases` in `domains/platform/app_versions.json`, so the message, the startup prompt and the app's
   release notes screen say the same thing. Name what teachers and members gain, not only the fixes.

   ```text
   *TSR app {version} is out* ✅

   What's new:
   •  {note 1}
   •  {note 2}

   Please update:
   Android: https://play.google.com/store/apps/details?id=com.thestrongrope
   iPhone: https://apps.apple.com/app/id6807232453
   ```

A build number that a store has already received cannot be sent again: a second tag for the same version fails at upload.

## The static site's content

The published articles and pages are files under `content/`. A change to them is a pull request like any other and goes
out with the next server release: the site is generated when the stack starts, and the API loads the content at each deploy.

## Not automated, and known gaps

- No workflow runs the tests on a pull request; step 2 of a server release is done by hand.
- The `v*` tag, its GitHub Release and the entry in `docs/status.md` are made by hand after the deploy.
- The web app's load time and the store consoles are checked by hand.
- Proven on 24 Dec 2026 with `app-v2.0.3+30`: a pushed tag starts both release workflows (one after the other), and each
  submits its build. If a tag starts nothing, look at the webhook's "Recent deliveries" on GitHub first. For Android, the Play
  account `codemagic-play-publisher` needs "Release to production" on the app (Play Console, "Users and permissions");
  without it the build fails at its last step, and can be started again by hand from the same tag, with the same build number.
