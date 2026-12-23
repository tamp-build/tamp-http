# Contributing to tamp-http

`tamp-http` is a satellite of [Tamp](https://github.com/tamp-build/tamp). The ground rules, the ADR process, the code style and what is out of scope are Tamp's, and they are written down once, in [Tamp's CONTRIBUTING.md](https://github.com/tamp-build/tamp/blob/main/CONTRIBUTING.md). Read that first. This file covers only what is specific to working in this repo.

## Getting set up

The projects target `net10.0` and `net11.0`, and `global.json` pins the .NET 11 SDK. You need both SDKs: SDK 10 cannot target `net11.0`, and the build project under `build/` runs on .NET 10.

```bash
dotnet --list-sdks
# 10.0.x, 11.0.x

git clone https://github.com/tamp-build/tamp-http.git
cd tamp-http
dotnet test Tamp.Http.slnx -p:TampCoreMode=package
```

`TampCoreMode` decides where Tamp.Core comes from:

- `package` uses the published Tamp.Core from nuget.org, at the version in `Directory.Packages.props`. CI and releases build this way.
- `project`, the default, references Tamp.Core's source from a sibling clone at `../tamp`. Use it when you are changing core and this repo together.

A clean build is zero warnings and zero errors, with every test green on both target frameworks. CI enforces that on every PR, on Linux and Windows.

## Pull request flow

1. **Open an issue first** for anything more involved than a typo.
2. **Branch from `main`**, one topic per branch.
3. **Tests are mandatory** for new behaviour. For a wrapper that means asserting the exact arguments it emits, checked against the tool's own `--help` or documentation at the wrapped version, not against what the code already does.
4. **Add a `CHANGELOG.md` entry.** Release notes are generated from it.
5. **Commit messages** use a conventional prefix (`feat:`, `fix:`, `docs:`, `build:`, `ci:`, `chore:`, `refactor:`, `test:`). The body explains the *why*; the diff already shows the *what*.
6. **Close the issue with a comment, not just a merge.** See [Closing an issue](#closing-an-issue). A `Closes #N` alone closes it silently.

## Closing an issue

An issue is a question someone asked. Closing it without answering leaves the next reader, human or agent, to reconstruct what happened from a diff.

**Never let a merge close an issue silently.** A `Closes #N` in a PR body closes the issue with no explanation attached, so post a closing comment as well. It is the only place the whole story is written down in one piece.

A closing comment says, briefly:

1. **What was done**, in a sentence or two, including anything that turned out differently from what the issue proposed, and why.
2. **Where it landed**: the PR, and the merge commit.
3. **Which release carries it**, with the version and package. If it is merged but unreleased, say that instead and say so plainly: *"merged to `main`, unreleased"*. Do not imply a fix is available when it is not installable.
4. **What was deliberately not done**: scope dropped, a follow-up filed, a constraint that could not be met. If the issue's acceptance criteria cannot be verified from here, say which ones and what would verify them.

When the fix ships later than the merge, the closing comment can only promise a version, and a promise is not the second half of this rule. Say "merged to `main`, unreleased" *and* apply the **`awaiting-release`** label. The release workflow then announces the version on every issue that is both cited in the release notes and carrying that label, so the loop closes without anyone remembering to close it.

The label is the part that matters. An undertaking in prose is not queryable, so a forgotten one is invisible; a label makes the set of issues waiting for a version a list anyone can pull. Both halves are required because either alone fails: the notes also cite issues for context, so announcing on every cited issue would claim a version for things that did not ship, and announcing on every labelled issue would claim one for fixes merged after the tag.

```markdown
Fixed in **Tamp.Grype 0.2.0** — https://www.nuget.org/packages/Tamp.Grype/0.2.0

PR #7, merged as `2031f57`. SARIF is now built from grype's JSON rather than patched after the
fact, because the affected version only exists in the message prose (see the PR for the measurements).

Not done: ingestion against GitLab itself is unverified. Schema-shaped correctness is necessary but
not sufficient, and the acceptance test needs a pipeline run.
```

The same rule holds for an issue closed **without** a change: say why (not reproducible, working as intended, superseded by #M). "Closed" with no comment reads as "ignored", and the question comes back.

## Releasing

A release is a `vX.Y.Z` tag on `main`. The tag sets the package version, so before tagging, set `<Version>` in `Directory.Build.props` to match and give `CHANGELOG.md` a section for that version. The `release` workflow then:

1. waits for CI on the tagged commit (the Linux and Windows jobs must have passed),
2. packs and pushes to nuget.org through trusted publishing, with no API key,
3. creates the GitHub Release for the tag from the CHANGELOG section and attaches the packages,
4. comments the version on every issue the notes cite that carries `awaiting-release`.

nuget.org can take 40 minutes to validate and index a new version. Until it has, the version is not installable, whatever the workflow's green check says.

## Reporting security issues

See [`SECURITY.md`](SECURITY.md). Do not open a public issue for a vulnerability.
