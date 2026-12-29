# Build pipeline proposal

## Goals

- Run the same required quality checks for pull requests and pushes to `main`.
- Publish a moving Docker `latest` tag only from a successful `main` build.
- Publish a Docker version tag and GitHub release only for an explicitly pushed Git tag.
- Keep credentials out of pull request builds and grant publishing permissions only to release jobs.

## Proposed workflow

Use a small CI workflow for validation and a dependent publish workflow (or publish jobs in the same workflow) for artifacts. A pull request should be able to run all validation without registry credentials. The publish jobs should depend on successful validation and have event-specific conditions.

| Event | Checks | Docker Hub | GitHub release |
| --- | --- | --- | --- |
| Pull request targeting `main` | Restore, build, tests, coverage, SonarQube, security scans, image build without push | No | No |
| Push to `main` | Same checks | Push `latest` only | No |
| Push of a version tag such as `v1.2.3` | Same checks against the tagged commit | Push `1.2.3` only | Create release/package |

Do not run publication for arbitrary tag names. Adopt a tag convention such as `vMAJOR.MINOR.PATCH` and use the exact tag name (or remove the leading `v`) as the image version. Avoid deriving a release version from the current branch for tag publication.

## Validation stages

1. **Checkout and tool setup:** Full history only where required for SonarQube blame data or version calculation; install the .NET 10 SDK.
2. **Restore and build:** `dotnet restore` and Release `dotnet build --no-restore` for `src/OnkelMato.BlogEngine.sln`.
3. **Automated tests:** Run `dotnet test` in Release, emit test results and Cobertura coverage, and upload the reports even on failure. Keep coverage thresholds as an explicit agreed quality gate; the current workflow asks for 80% but should be checked against the actual baseline before making it blocking.
4. **SonarQube:** Use SonarScanner for .NET begin/build/test/end so the analysis receives compiled code and coverage. Configure a project key and server URL in repository variables, and store the Sonar token as a secret. Require the Quality Gate on pull requests after the existing baseline is reviewed.
5. **DevSecOps checks:**
   - Dependency vulnerability review for NuGet packages (for example `dotnet list package --vulnerable`) and Dependabot alerts/updates.
   - Secret scanning (GitHub secret scanning or an equivalent scanner) to detect committed credentials.
   - Code security scanning with CodeQL for C# on pull requests and `main`.
   - Container image vulnerability scanning (for example Trivy) after building the image; fail on agreed severity levels and publish the scan report as an artifact.
   - Optional SBOM generation (CycloneDX) and image signing/attestation for release images.
6. **Container validation:** Build the Web Docker image for `linux/amd64` and `linux/arm64` on pull requests with push disabled. Publish only after all required checks pass.

Start with actionable gates: block on known critical/high vulnerabilities and failed Sonar Quality Gate, then tune false positives and thresholds through documented policy. Keep scanner versions pinned and update them deliberately.

## Docker and release rules

- `latest` is mutable and is published only on a successful push to `main`.
- A versioned Docker tag is published only when the GitHub event is a push of a matching version tag (recommended `v*.*.*`), and only the version tag is published for that event. Do not publish `latest` on tag events.
- Pull requests build the image but never log in to Docker Hub or push.
- Docker login and release token access belong only to the gated publish jobs. Use GitHub Actions permissions with least privilege and pin third-party actions to reviewed immutable SHAs.
- If a tag can point to a commit that is not on `main`, either require release tags to target a commit reachable from `main` or make the policy explicit. The publish job should still run the full validation against the tagged commit.

## Current workflow issues to address

- `.github/workflows/docker-image.yml` puts `if` under `with` for the build steps. `if` must be a step/job condition; as written it is passed as an action input and does not reliably prevent the step from running.
- Docker login currently has no event condition, so it can be attempted for pull requests. Move it into publish-only jobs.
- The Docker workflow triggers on every tag (`'*'`) and can run the `main` publication logic in an event matrix that is difficult to reason about. Separate validation from event-specific publishing and constrain tags to the release pattern.
- The Docker workflow currently makes an image tag from GitVersion's `majorMinorPatch`; for releases use the pushed tag as the source of truth, and gate that step on a matching tag event.
- `.github/workflows/Release-Package.yaml` already restores, builds, tests, collects coverage, and prepares a ZIP, but it runs those steps for PRs and ordinary `main` pushes too. Keep validation on these events, while gating GitHub release creation strictly to matching tag pushes.
- The coverage summary is configured with an 80% floor. Confirm that it reflects a sustainable baseline and ensure the test command's logger is supported by the test projects before relying on uploaded result files.
- There is no SonarQube analysis or automated dependency, secret, source-code, or container security scan in the current workflows.

## Suggested rollout

1. Consolidate common restore/build/test/coverage steps into a required validation workflow.
2. Add SonarQube and security scans; review initial findings and agree on fail thresholds.
3. Make the validation workflow a required branch protection check for `main`.
4. Add separate `main` and version-tag publish conditions, with no registry secrets available to PR jobs.
5. Test the event matrix with a pull request, a `main` push, and a disposable version tag before relying on it for a release.

## Required repository configuration

- `DOCKERHUB_USERNAME` variable and `DOCKERHUB_TOKEN` secret, scoped to the publishing job.
- SonarQube server URL and project key variables plus a Sonar token secret (or SonarCloud equivalents).
- GitHub branch protection requiring validation and SonarQube checks.
- A release tag convention and an agreed policy for tags not reachable from `main`.
