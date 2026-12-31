# Releasing TranslationPortal

A release is one commit on `main`, the tag `v<version>` on it, and a GitHub release of that tag holding the two packages
built from that commit. `<version>` is the three-part number, such as `0.1.0`. Commands are PowerShell, run from the
repository root.

## Before you start

- A PC that builds the release packages: both runtime folders of [`README.md`](README.md) *Build from source*.
- `main` checked out with nothing modified, equal to `origin/main`, and the **Checks** workflow green on it.
- A GitHub sign-in that may push to the repository and create its releases.

## 1. Set the version

`<Version>` in [`src/TranslationPortal/TranslationPortal.csproj`](src/TranslationPortal/TranslationPortal.csproj) is the
version's one home. The package names, the installer's version, **About** in Settings → General, and the `version` of
`settings.json` and of every export file all come from it.

- It never goes down and no two releases share one: a build refuses a settings or export file carrying a higher
  version, and the installer refuses to install over a higher one.
- A change that adds to what `settings.json` or an export file holds raises it in the same change, so that earlier
  builds refuse the new files instead of dropping the new choice. A release takes the number as it stands if it is
  already above the last release's; otherwise raise it now.
- The Settings checks pin the number. After raising it, run
  `dotnet test --filter FullyQualifiedName~TranslationPortal.Tests.Settings` and make each failing check name the new
  number. Documents at `0.0.N` in those checks stand for development builds before 0.1.0, the first release: leave them.

## 2. Date the changelog

In [`CHANGELOG.md`](CHANGELOG.md), rename `## [Unreleased]` to `## [<version>] - <YYYY-MM-DD>` and add a new, empty
`## [Unreleased]` above it. `RepositoryReadmeTests` pins that shape.

## 3. Check, then commit

```powershell
dotnet build
dotnet format TranslationPortal.slnx --verify-no-changes
dotnet test
```

The whole suite takes about 11 minutes and its page checks time out under other load, so run nothing else meanwhile.
Commit the version and the changelog as `Release <version>`. Build the packages only after this commit, with nothing
modified: the build stamps the commit's hash into `TranslationPortal.exe` (its product version reads
`<version>+<commit hash>`), which ties a package to its commit.

## 4. Build the packages

```powershell
dotnet publish src/TranslationPortal -c Release --self-contained true "-p:VisualCppRuntimeDirectory=<CRT folder>" "-p:CudaRuntimeDirectory=<CUDA folder>"
```

It first deletes the earlier packages and empties the publish folder, then writes
`TranslationPortal-<version>-win-x64.msi` and `.zip` to `src\TranslationPortal\bin\Release\`. Each is about 1 GB and
must stay under 2 GiB, GitHub's limit for one release file.

## 5. Check the packages

```powershell
$env:TRANSLATIONPORTAL_PUBLISHED_FOLDER = "$PWD\src\TranslationPortal\bin\Release\net10.0-windows\win-x64\publish"
$env:TRANSLATIONPORTAL_PACKAGES_FOLDER = "$PWD\src\TranslationPortal\bin\Release"
dotnet test --filter FullyQualifiedName~TranslationPortal.Tests.Start
Remove-Item Env:TRANSLATIONPORTAL_PUBLISHED_FOLDER, Env:TRANSLATIONPORTAL_PACKAGES_FOLDER
Get-FileHash src\TranslationPortal\bin\Release\TranslationPortal-*-win-x64.* -Algorithm SHA256
```

The first two lines switch on the checks of the published folder and of both packages, which otherwise skip. They read
the version from the Debug build, so that build must be of the same commit. Keep the two hashes for the release notes.

No check installs the package: on a desktop, install the `.msi`, start TranslationPortal from the Start menu, see
`<version>` under **About** in Settings → General, and uninstall it.

## 6. Push and tag

```powershell
git push origin main
```

Wait for **Checks** to pass on the pushed commit, then:

```powershell
git tag -a v<version> -m "TranslationPortal <version>"
git push origin v<version>
```

## 7. Publish the GitHub release

The release is titled `TranslationPortal <version>`. Its notes are for someone deciding whether to download: the few
changes that matter most in a call, a short line each, never the changelog's section pasted; a link to that section at
the tag for the rest; what someone updating must know; a pointer to the README's *Install*; and the SHA-256 of each
package. Keep each paragraph and list item on one line: GitHub shows a release's line breaks as written.

Create it as a draft, upload both packages, and publish only then, so `releases/latest`, which `README.md` links, never
names a release without its packages. GitHub's web page and its `gh` command do this; so does its REST API, here with
the sign-in Git already holds and the notes in `notes.md`:

```powershell
$version = '<version>'
$token = ("protocol=https`nhost=github.com`n" | git credential fill | Where-Object { $_ -like 'password=*' }).Substring(9)
$headers = @('-H', "Authorization: Bearer $token", '-H', 'Accept: application/vnd.github+json')
$repository = 'BrianWeiHaoMa/TranslationPortal'

# Read through .NET: in Windows PowerShell a string from Get-Content takes its file's path into the JSON, which GitHub rejects.
$draft = @{ tag_name = "v$version"; name = "TranslationPortal $version"; body = [IO.File]::ReadAllText("$PWD\notes.md"); draft = $true }
[IO.File]::WriteAllText("$PWD\release.json", ($draft | ConvertTo-Json))
$release = curl.exe -sS @headers -X POST --data-binary '@release.json' "https://api.github.com/repos/$repository/releases" | ConvertFrom-Json
$release | Select-Object id, tag_name, draft, message

foreach ($ending in 'msi', 'zip') {
    $name = "TranslationPortal-$version-win-x64.$ending"
    curl.exe -sS @headers -H 'Content-Type: application/octet-stream' -X POST -T "src\TranslationPortal\bin\Release\$name" `
        "https://uploads.github.com/repos/$repository/releases/$($release.id)/assets?name=$name" | ConvertFrom-Json |
        Select-Object name, state, size, digest, message
}

[IO.File]::WriteAllText("$PWD\release.json", '{ "draft": false, "make_latest": "true" }')
curl.exe -sS @headers -X PATCH --data-binary '@release.json' "https://api.github.com/repos/$repository/releases/$($release.id)" |
    ConvertFrom-Json | Select-Object html_url, draft, tag_name, message
```

An answer with a `message` is a refusal: read it before going on. Each upload answers with the file's `state`
(`uploaded`), `size` and `digest`, and the digest must equal the hash from step 5. Never print `$token`, and delete
`release.json` and `notes.md` afterwards.

## 8. Confirm

- The release page lists both packages, and `https://github.com/BrianWeiHaoMa/TranslationPortal/releases/latest` opens
  this release.
- `git status` shows nothing modified, and `main` and the tag are on `origin`.
