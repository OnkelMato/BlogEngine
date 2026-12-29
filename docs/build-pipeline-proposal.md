# Build pipeline proposal

Use one GitHub Actions workflow with explicit job dependencies for validation and publication. Keep the existing Docker repository and the existing `v0.7.1` style of Git tags. Build and scan images before granting a job permission to publish them.

This document proposes the replacement for `docker-image.yml` and `Release-Package.yaml`; the workflows have not been replaced yet.

## Event and publishing contract

| Event | Tests and source checks | Container validation | Docker tags published | ZIP / GitHub release |
| --- | --- | --- | --- | --- |
| PR targeting `main` | .NET and JavaScript tests, coverage, security; Sonar on trusted PRs | Build, scan and smoke test amd64 | None | None |
| Push to `main` | All checks, including Sonar Quality Gate | Build and scan amd64 + arm64; smoke test amd64 | `latest` only | None |
| Push of `v1.2.3` | All checks against the tagged commit | Build and scan amd64 + arm64; smoke test amd64 | `1.2.3` only | Versioned ZIP / release `v1.2.3` |
| Other tags | No publication | None | None | None |
| Scheduled security scan | Re-audit current dependencies | Rescan published digests | None | None |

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

Give the CI gate a stable check name and require it in branch protection. Run it even when a dependency fails or is skipped, then explicitly inspect every required result, including event validation. Only the documented fork Sonar exclusion is acceptable; skipped tests, failed scanners, missing reports and cancelled builds must fail the gate. Avoid workflow path filters that leave required checks pending.

## Tests and SonarQube

Run the entire solution, including all test projects added to it. Standardize the coverage collector across test projects and use the built-in TRX logger, so result collection does not depend on a logger installed in just one project. The tracked Core test project already has Coverlet and the NUnit XML logger; there is no need to replace NUnit itself.

The trusted .NET job should run in this order:

1. Checkout the intended revision with full history. For Sonar PR analysis, use the PR head and fetch its base branch; tests and coverage in that job must describe the same revision. Require branches to be up to date before merging, and validate the resulting commit again on `main`.
2. Restore with NuGet Audit enabled and its policy enforced.
3. Begin SonarScanner for .NET.
4. Build Release once, with `ContinuousIntegrationBuild=true` and portable PDBs for coverage. The Web project currently disables Release PDBs, so this needs an explicit CI override.
5. Test with `--no-build --no-restore`, TRX output, and Coverlet formats `opencover,cobertura` in a deterministic results directory.
6. End Sonar analysis and wait for its Quality Gate. Upload available results even on failure, while preserving the original failure status.

Use `sonar.cs.opencover.reportsPaths` for C# coverage. Keep Cobertura for the GitHub summary; it is not the C# coverage input for this design. Scanner begin, build, tests and end must share a workspace. [Sonar .NET coverage documentation](https://docs.sonarsource.com/sonarqube-server/analyzing-source-code/test-coverage/dotnet-test-coverage).

Run the existing Markdown editor tests separately:

```sh
node --test src/OnkelMato.BlogEngine.Web/wwwroot/js/markdown-editor.test.cjs
```

These tests use Node's built-in runner and do not require an npm install. Pin a supported Node version in CI. Add JavaScript coverage import later if needed; C# coverage must not be presented as coverage of JavaScript code.

Use SonarQube for code quality and source security analysis initially. Evaluate CodeQL later if it provides needed additional rules; introducing both immediately adds overlapping analysis and maintenance.

Configure the Sonar gate around new code, initially targeting 80% new-code coverage and no new blocker/critical issues under the selected quality profile. Report overall coverage as a baseline. Confirm the baseline and gate configuration before requiring the check. The existing `thresholds: '0 80'` does **not** enforce 80% coverage: `fail_below_min` uses the lower threshold, currently zero. [Coverage summary input definitions](https://github.com/irongut/CodeCoverageSummary#inputs).

An analysis upload is insufficient to unblock publication. Set `sonar.qualitygate.wait=true` with a bounded timeout; a failed gate, server error or timeout blocks publication. Tag analyses should use an explicitly named Sonar branch such as `release/1.2.3`, with `main` as its new-code reference, so releasing an older commit does not replace the Sonar `main` analysis. Verify branch and PR analysis support in the installed Sonar edition before implementation. [Quality Gate parameters](https://docs.sonarsource.com/sonarqube-server/analyzing-source-code/analysis-parameters/parameters-not-settable-in-ui), [PR analysis](https://docs.sonarsource.com/sonarqube-server/analyzing-source-code/pull-request-analysis/introduction).

## PR trust and secrets

Same-repository contributor PRs may run Sonar using a project-scoped analysis token. Treat fork and Dependabot PRs as untrusted: run builds, tests, coverage and local security scans without repository secrets; report Sonar as unavailable for that event. Never use `pull_request_target` to execute PR code with secrets.

The required CI gate accepts this explicit Sonar exclusion for untrusted PRs. Every `main` and release-tag run must have working Sonar configuration and pass its gate before publishing. A missing token on a publishing event is a configuration failure, rather than a successful skipped analysis. Publication therefore always includes Sonar analysis.

Use `contents: read` by default and disable persisted checkout credentials in build jobs. Limit Docker credentials to publishing jobs. Use `GITHUB_TOKEN` with `contents: write` only for the GitHub release job, replacing the existing repository PAT. If SARIF upload is enabled, grant its required permission only to that upload job; retain scan reports as artifacts when upload is unavailable.

## DevSecOps checks with explicit failure rules

| Concern | Initial tool | Blocking policy |
| --- | --- | --- |
| Direct and transitive NuGet dependencies | NuGet Audit during restore | High/critical vulnerabilities and unavailable audit data fail |
| Source quality and security | SonarQube | Configured Quality Gate must pass on trusted events |
| Committed secrets | Gitleaks | Findings fail; narrowly allowlist reviewed demo fixtures |
| Docker/configuration mistakes | Trivy configuration scan | High/critical findings fail after initial triage |
| OS and packaged dependency vulnerabilities | Trivy image scan | Scan every published platform; high/critical findings fail |
| Dependency maintenance | Dependabot for NuGet, Actions and Docker | Updates pass the same required PR checks |

Configure `NuGetAudit=true`, `NuGetAuditMode=all`, and promote `NU1903`/`NU1904` to errors; also fail on audit-source errors such as `NU1900`/`NU1905`. Keep lower severity findings visible. A command that only lists vulnerabilities is not an enforcement mechanism. [NuGet Audit configuration and warning codes](https://learn.microsoft.com/en-us/nuget/concepts/auditing-packages).

Every suppression should identify a specific finding, reason, owner and expiry. Existing findings need triage before enabling blocking scans; do not hide an entire directory or disable all unfixed findings. The repository includes signing/demo key files, so confirm their purpose and ensure they never enter the Web image or release ZIP.

Generate an SBOM per published platform and retain it with scan results and image digests. A separate scheduled `.github/workflows/security.yml` should re-audit dependencies and rescan the currently published image digests with fresh advisory data; new vulnerabilities can appear without a code change. Scheduled checks never publish images. Signing and provenance can follow once this core pipeline is operating.

## Build, scan and publish the same images

For PRs, build an amd64 image and smoke test it to keep feedback time manageable. On `main` and version tags, export a multi-platform OCI artifact containing both amd64 and arm64 manifests. Extract/select each platform explicitly for scanning; a successful scan of the default platform is insufficient. Run at least an amd64 startup smoke test using a temporary SQLite volume and the documented production settings. This does not claim arm64 runtime test coverage.

After all checks pass, copy the saved OCI artifact to Docker Hub, preserving the manifest digests, for example with Skopeo's `copy --all --preserve-digests`. Verify the remote digest and platform list. This avoids rebuilding after the scan and avoids temporary registry tags, preserving the requirement that a main build publishes only `latest`. [Skopeo copy options](https://github.com/containers/skopeo/blob/main/docs/skopeo-copy.1.md).

The existing Dockerfile also needs review as part of implementation: copy all referenced project files before the initial restore, remove unnecessary runtime tools, clean package-manager lists, replace world-writable data permissions with ownership for the runtime user, and exclude test sources, reports and signing fixtures from image/release contents. Pin base image digests and update them through dependency PRs so rebuilding a release does not silently select a different base.

The .NET validation job compiles source for analysis and tests; the Dockerfile builds the deployable image. The guarantee is that the **published image is the scanned image**, rather than a promise to perform only one compilation across every job.

## Publication guards and retries

The main publishing job needs successful CI and an exact event condition:

```yaml
if: github.event_name == 'push' && github.ref == 'refs/heads/main'
```

The version publishing job needs successful CI, a tag-push event, the validated version output, and confirmation that the peeled tag commit is reachable from `main`. Immediately before publication, recheck that the remote tag still points to that validated commit. Protect release tags against movement/deletion and reject a version already published with different contents.

Place `if` at step/job level. The existing Docker workflow places it inside `with`, so all three build steps are currently eligible to execute; an action input cannot implement the required event guard. Scope Docker login to the selected publisher as well.

Cancel superseded PR runs. Serialize `latest` publishers without cancelling a publisher during its write, and check the current remote `main` SHA inside that serialized job before pushing; stale runs should skip publication. Concurrency alone does not guarantee commit order. Use independent concurrency groups for version tags so separate releases cannot cancel one another. [GitHub concurrency behavior](https://docs.github.com/en/actions/using-jobs/using-concurrency).

For releases, preserve the version in assembly/package metadata, ZIP filename and OCI labels. Generate the ZIP from the same commit, scan its contents, and attach its checksum, SBOMs and image digests to the release. Publish the GitHub release after the versioned Docker image is available. The registry and GitHub release cannot be updated atomically: a retry should reuse the original artifacts, verify an already published identical image, and finish the release. It must not overwrite an existing version with a new rebuild.

## Implementation sequence and acceptance checks

1. First fix the existing Docker conditions and login scope to stop unintended pushes. Verify that PRs push nothing, `main` pushes only `latest`, and a version tag pushes only its normalized version.
2. Replace both current workflows with the single gated `ci.yml`; configure `SONAR_HOST_URL`, `SONAR_PROJECT_KEY`, `SONAR_TOKEN`, `DOCKERHUB_USERNAME` and `DOCKERHUB_TOKEN`. Pin action SHAs, SDK/tool versions and container digests; configure Dependabot to update them.
3. Standardize test reporting/coverage across the solution, enable the Sonar project and baseline, then enable required security gates after triage. Add the scheduled security workflow.
4. Enable branch/tag protection and require the aggregate CI gate once the workflow runs reliably.

Before enabling publication, exercise event conditions without pushing: trusted PR, fork PR, `main` push, `v1.2.3`, malformed version tag and non-main tag commit. Also demonstrate that failed tests, missing coverage reports, Sonar failure/timeout, vulnerabilities in either architecture, and missing publishing secrets prevent publication. Check that an older main run cannot replace a newer `latest`, reruns cannot replace version contents, and tag events leave `latest` unchanged.
