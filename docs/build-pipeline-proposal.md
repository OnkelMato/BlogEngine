# Build pipeline proposal

Use one GitHub Actions workflow with explicit job dependencies for validation and publication. Keep the existing Docker repository and the existing `v0.7.1` style of Git tags. Build and scan images before granting a job permission to publish them.

The original Docker and release workflows have been replaced with `.github/workflows/ci.yml`. Scheduled dependency and image rescans are in `.github/workflows/security.yml`. This implementation follows the event gating, test, Sonar, scan, artifact, container smoke-test, and publication flow below. Remaining setup and hardening items are listed in the repository configuration section at the end; until those are configured and the checks pass on GitHub, publication is intentionally blocked.

## Repository configuration required

Set these Actions variables and secrets before the first trusted push to `main` or release tag:

| Kind | Name | Purpose |
| --- | --- | --- |
| Variable | `SONAR_HOST_URL` | Reachable SonarQube Server or SonarQube Cloud URL. The runner must trust its TLS certificate. |
| Variable | `SONAR_PROJECT_KEY` | Existing Sonar project key for this repository. |
| Variable | `SONAR_ORGANIZATION` | SonarQube Cloud organization key; optional for SonarQube Server. |
| Secret | `SONAR_TOKEN` | Token allowed to analyze that project. Required on `main`, version tags, and same-repository PRs. Fork and Dependabot PRs intentionally run without it. |
| Variable | `DOCKERHUB_USERNAME` | Docker Hub account/namespace that owns `onkelmatoblogengineweb`; the existing image path in `docs/docker.md` uses `thomasley`. |
| Secret | `DOCKERHUB_TOKEN` | Docker Hub access token with permission to push that repository. The scheduled scan expects the published repository to be public. |

Also configure:

- Create the Sonar project and token. Sonar findings are uploaded for trusted events, but the workflow does not wait for or enforce the Sonar Quality Gate; findings remain available in Sonar and do not block CI or publication. Enable branch and pull-request analysis in the chosen Sonar edition if you want those views and PR decoration.
- In GitHub Actions settings, allow `GITHUB_TOKEN` to have write access for the release job. The workflow scopes `contents: write` to publication only; no `REPO_TOKEN` PAT is needed.
- Protect `main`, require the `ci-gate` check, and require branches to be up to date. Protect `v*` tags from movement/deletion. Review the actual check name shown by the first Actions run before adding the required check.
- Ensure the Docker Hub repository exists and has the expected name. If it is private, configure authentication for the scheduled rescan as well; currently it deliberately scans the public published image anonymously.
- Review Gitleaks and Trivy findings from the first run. Rotate any real exposed credentials and add only narrow, documented allowlists for confirmed demo material. Findings are blocking by design.

The workflow currently pins GitHub Actions to commit SHAs, pins the .NET base-image manifest digests, and uses explicit versions for scanners. Dependabot is configured for NuGet, Actions, and the Dockerfiles. Scanner image versions in workflow command lines still need a deliberate review/update process because Dependabot does not update those shell arguments. Update them together with their CLI options.

The Signing project is outside the solution and has no source entry point; it is not included in CI or in the web image. Its separate Dockerfile remains unvalidated and should not be used until that project is implemented and its image context is corrected.

## Event and publishing contract

| Event | Tests and source checks | Container validation | Docker tags published | ZIP / GitHub release |
| --- | --- | --- | --- | --- |
| PR targeting `main` | .NET and JavaScript tests, coverage, security; Sonar on trusted PRs | Build, scan and smoke test amd64 | None | None |
| Push to `main` | All required checks; Sonar analysis is submitted without waiting for its Quality Gate | Build and scan amd64 + arm64; smoke test amd64 | `latest` only | None |
| Push of `v1.2.3` | All required checks against the tagged commit; Sonar analysis is submitted without waiting for its Quality Gate | Build and scan amd64 + arm64; smoke test amd64 | `1.2.3` only | Versioned ZIP / release `v1.2.3` |
| Publish a GitHub release for `v1.2.3` | Same release checks | Build and scan amd64 + arm64; smoke test amd64 | `1.2.3` only | Attach release assets to the existing release, preserving its notes |
| Other tags | No publication | None | None | None |
| Scheduled security scan | Re-audit current dependencies | Rescan published digests | None | None |

The workflow also supports manual dispatch on a version tag to retry publication. Tag pushes and release publication can both start runs; publishers for the same version are serialized, and a run skips publication when all release assets already exist. Existing partial assets must match the generated files; they are never overwritten. The release tag must point to a commit containing the workflow changes, and its commit must be reachable from `main`.

Use a coarse `v[0-9]*` Actions trigger and then validate the entire tag against `^v(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$`. The trigger alone does not validate SemVer; malformed matching tags fail validation. This initial policy supports stable releases; add prerelease support deliberately if needed.

The tag supplies the version: `v1.2.3` becomes image tag and package version `1.2.3`. Do not automatically create `1`, `1.2`, branch or SHA Docker tags. Record the commit SHA in OCI labels and the build summary instead. Ordinary `main` builds must not calculate and publish a release version through GitVersion.

## Workflow structure

Create `.github/workflows/ci.yml`. Keep jobs in the same workflow so that `needs` connects publishing to the checks for that exact run and commit.

```mermaid
flowchart TD
    P[Validate event, revision and version] --> T[Build, .NET tests, coverage and Sonar]
    P --> J[JavaScript tests]
    P --> S[Secret and configuration scans]
    T --> I[Build container artifacts, scan each platform, smoke test]
    J --> I
    S --> I
    I --> G[Required CI gate]
    T --> G
    J --> G
    S --> G
    G --> M[main push: publish latest]
    G --> V[Version tag push: publish version]
    V --> R[Publish GitHub release and ZIP]
```

The .NET job also enforces NuGet Audit during restore. The container job prepares and scans the release ZIP only on version-tag events. Publishing jobs download artifacts from their own run and never rebuild them. PRs stop after the CI gate.

Both the CI validation job and the scheduled dependency audit install the .NET 11 SDK (`11.0.x`). All solution projects target `net11.0`; local SDK selection is defined by the root `global.json`. The Web Dockerfile uses digest-pinned .NET 11 SDK and ASP.NET Core 11 images with `src` as its build context.

Give the CI gate a stable check name and require it in branch protection. Run it even when a dependency fails or is skipped, then explicitly inspect every required result, including event validation. Only the documented fork Sonar exclusion is acceptable; skipped tests, failed scanners, missing reports and cancelled builds must fail the gate. Avoid workflow path filters that leave required checks pending.

## Tests and SonarQube

Run the entire solution, including all test projects added to it. Standardize the coverage collector across test projects and use the built-in TRX logger, so result collection does not depend on a logger installed in just one project. The tracked Core test project already has Coverlet and the NUnit XML logger; there is no need to replace NUnit itself.

The trusted .NET job should run in this order:

1. Checkout the intended revision with full history. For Sonar PR analysis, use the PR head and fetch its base branch; tests and coverage in that job must describe the same revision. Require branches to be up to date before merging, and validate the resulting commit again on `main`.
2. Restore with NuGet Audit enabled and its policy enforced.
3. Begin SonarScanner for .NET.
4. Build Release once, with `ContinuousIntegrationBuild=true` and portable PDBs for coverage. The Web project currently disables Release PDBs, so this needs an explicit CI override.
5. Test with `--no-build --no-restore`, TRX output, and Coverlet formats `opencover,cobertura` in a deterministic results directory.
6. End Sonar analysis and upload available test and coverage results even on failure, while preserving the original failure status. The Sonar Quality Gate is not enforced by this workflow.

Use `sonar.cs.opencover.reportsPaths` for C# coverage. Keep Cobertura for the GitHub summary; it is not the C# coverage input for this design. Scanner begin, build, tests and end must share a workspace. [Sonar .NET coverage documentation](https://docs.sonarsource.com/sonarqube-server/analyzing-source-code/test-coverage/dotnet-test-coverage).

Run the existing Markdown editor tests separately:

```sh
node --test src/OnkelMato.BlogEngine.Web/wwwroot/js/markdown-editor.test.cjs
```

These tests use Node's built-in runner and do not require an npm install. Pin a supported Node version in CI. Add JavaScript coverage import later if needed; C# coverage must not be presented as coverage of JavaScript code.

Use SonarQube for code quality and source security analysis initially. Evaluate CodeQL later if it provides needed additional rules; introducing both immediately adds overlapping analysis and maintenance.

The coverage summary reports overall coverage as a baseline. The existing `thresholds: '0 80'` does **not** enforce 80% coverage: `fail_below_min` uses the lower threshold, currently zero. [Coverage summary input definitions](https://github.com/irongut/CodeCoverageSummary#inputs).

The workflow submits Sonar analysis but does not wait for the Quality Gate; a failed gate, server-reported code-quality finding, or gate timeout does not block publication. Tag analyses use an explicitly named Sonar branch such as `release/1.2.3`, with `main` as its new-code reference, so releasing an older commit does not replace the Sonar `main` analysis. Verify branch and PR analysis support in the installed Sonar edition if those views are needed. [PR analysis](https://docs.sonarsource.com/sonarqube-server/analyzing-source-code/pull-request-analysis/introduction).

## PR trust and secrets

Same-repository contributor PRs may run Sonar using a project-scoped analysis token. Treat fork and Dependabot PRs as untrusted: run builds, tests, coverage and local security scans without repository secrets; report Sonar as unavailable for that event. Never use `pull_request_target` to execute PR code with secrets.

The required CI gate accepts this explicit Sonar exclusion for untrusted PRs. Every `main` and release-tag run must have working Sonar configuration and pass its gate before publishing. A missing token on a publishing event is a configuration failure, rather than a successful skipped analysis. Publication therefore always includes Sonar analysis.

Use `contents: read` by default and disable persisted checkout credentials in build jobs. Limit Docker credentials to publishing jobs. Use `GITHUB_TOKEN` with `contents: write` only for the GitHub release job, replacing the existing repository PAT. If SARIF upload is enabled, grant its required permission only to that upload job; retain scan reports as artifacts when upload is unavailable.

## DevSecOps checks with explicit failure rules

| Concern | Initial tool | Blocking policy |
| --- | --- | --- |
| Direct and transitive NuGet dependencies | NuGet Audit during restore | High/critical vulnerabilities and unavailable audit data fail |
| Source quality and security | SonarQube | Analysis is uploaded on trusted events; Quality Gate is informational and non-blocking |
| Committed secrets | Gitleaks | Findings fail; narrowly allowlist reviewed demo fixtures |
| Docker/configuration mistakes | Trivy configuration scan | High/critical findings fail after initial triage |
| OS and packaged dependency vulnerabilities | Trivy image scan | Scan every published platform; high/critical findings fail |
| Dependency maintenance | Dependabot for NuGet, Actions and Docker | Updates pass the same required PR checks |

Configure `NuGetAudit=true`, `NuGetAuditMode=all`, and promote `NU1903`/`NU1904` to errors; also fail on audit-source errors such as `NU1900`/`NU1905`. Keep lower severity findings visible. A command that only lists vulnerabilities is not an enforcement mechanism. [NuGet Audit configuration and warning codes](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages).

Every suppression should identify a specific finding, reason, owner and expiry. Existing findings need triage before enabling blocking scans; do not hide an entire directory or disable all unfixed findings. The repository includes signing/demo key files, so confirm their purpose and ensure they never enter the Web image or release ZIP.

Generate an SBOM per published platform and retain it with scan results and image digests. A separate scheduled `.github/workflows/security.yml` should re-audit dependencies and rescan the currently published image digests with fresh advisory data; new vulnerabilities can appear without a code change. Scheduled checks never publish images. Signing and provenance can follow once this core pipeline is operating.

## Build, scan and publish the same images

For PRs, build an amd64 image and smoke test it to keep feedback time manageable. On `main` and version tags, export a multi-platform OCI artifact containing both amd64 and arm64 manifests. Extract/select each platform explicitly for scanning; a successful scan of the default platform is insufficient. Skopeo exports a single-platform Docker archive from the OCI artifact for each architecture. Trivy scans those Docker archives directly with `--input`, avoiding both the OCI-versus-Docker archive mismatch and Docker Desktop/containerd image-store layer extraction errors. `docker load` imports the amd64 archive for the startup smoke test. Run the smoke test using a temporary SQLite volume and the documented production settings. This does not claim arm64 runtime test coverage.

After all checks pass, copy the saved OCI artifact to Docker Hub, preserving the manifest digests, for example with Skopeo's `copy --all --preserve-digests`. Verify the remote digest and platform list. This avoids rebuilding after the scan and avoids temporary registry tags, preserving the requirement that a main build publishes only `latest`. [Skopeo copy options](https://github.com/containers/skopeo/blob/main/docs/skopeo-copy.1.md).

Implemented in the Web Dockerfile: all referenced project files are copied before restore; runtime editor/network tools and world-writable permissions were removed; the runtime data directory belongs to the non-root app user; NuGet Audit blocks high/critical findings during image restore; and the Docker ignore rules exclude tests, reports and Signing fixtures. Both .NET base images are pinned by manifest digest and Dependabot tracks their Dockerfile updates.

The .NET validation job compiles source for analysis and tests; the Dockerfile builds the deployable image. The guarantee is that the **published image is the scanned image**, rather than a promise to perform only one compilation across every job.

## Publication guards and retries

The main publishing job needs successful CI and an exact event condition:

```yaml
if: github.event_name == 'push' && github.ref == 'refs/heads/main'
```

The version publishing job needs successful CI, a tag-push event, the validated version output, and confirmation that the peeled tag commit is reachable from `main`. Immediately before publication, recheck that the remote tag still points to that validated commit. Protect release tags against movement/deletion and reject a version already published with different contents.

Place `if` at step/job level. The existing Docker workflow places it inside `with`, so all three build steps are currently eligible to execute; an action input cannot implement the required event guard. Scope Docker login to the selected publisher as well.

Cancel superseded PR runs. Serialize `latest` publishers without cancelling a publisher during its write, and check the current remote `main` SHA inside that serialized job before pushing; stale runs should skip publication. Concurrency alone does not guarantee commit order. Use independent concurrency groups for version tags so separate releases cannot cancel one another. [GitHub concurrency behavior](https://docs.github.com/en/actions/using-jobs/using-concurrency).

For releases, preserve the version in assembly/package metadata, ZIP filename and OCI labels. Generate the ZIP from the same commit, scan its contents, and attach its checksum, SBOMs, image scan reports and image digest to the release. Publish the GitHub release after the versioned Docker image is available. The image publisher verifies an existing version tag has the same manifest digest before treating it as a retry; a different digest is rejected. Rerun failed publisher jobs in the original workflow run so they reuse the already scanned artifacts. Existing release notes and assets are preserved; an asset with different contents stops publication for manual inspection.

## Rollout and acceptance checks

1. Implemented: replaced the old Docker and release workflows with the gated CI workflow. Its publication guards permit PRs to publish nothing, `main` to publish `latest`, and valid reachable SemVer tags to publish the normalized version.
2. Implemented: standardized TRX and OpenCover/Cobertura outputs, pinned GitHub Actions and .NET image digests, added Dependabot, and added a weekly scheduled dependency/image rescan.
3. Configure the Sonar project and required Actions variables/secrets above. Review initial Sonar, Gitleaks and Trivy findings; the strict scanners can block the first runs until genuine findings are fixed or narrowly allowlisted.
4. Protect `main` and `v*` tags and require the aggregate `ci-gate` check after the first successful workflow run.

Before enabling publication, exercise event conditions without pushing: trusted PR, fork PR, `main` push, `v1.2.3`, malformed version tag and non-main tag commit. Also demonstrate that failed tests, missing coverage reports, Sonar failure/timeout, vulnerabilities in either architecture, and missing publishing secrets prevent publication. Check that an older main run cannot replace a newer `latest`, reruns cannot replace version contents, and tag events leave `latest` unchanged.
