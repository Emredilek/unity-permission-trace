# Unity Permission Trace

Unity 6 · Android · Editor and command line · MIT · 0.1.0 preview

Open an existing Android App Bundle and see the permissions that actually ship. Pair it with the matching Unity Gradle outputs to see which libraries asked for them, compare the next release and preview which other libraries declare a shared permission.

[![Permission Trace demo showing which SDKs declare the camera permission](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/permission-trace-preview.gif)](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/permission-trace-demo.mp4)

[**Download the Unity package**](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/com.emredilek.permission-trace-0.1.0.tgz) · [Full demo · MP4 · 32 seconds](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/permission-trace-demo.mp4) · [Screenshots](#screenshots)

**Why is CAMERA in the build?** In this sample, a camera kit and a QR reader both declare the permission. Previewing the build without the camera kit leaves the QR reader as a known source. The preview leaves your project unchanged.

[Türkçe kullanım](Documentation~/TR.md) · [Release notes](CHANGELOG.md) · [License](LICENSE.md)

## Quick start

1. In Unity Package Manager, open the **+** menu and choose **Install package from tarball**. Select `com.emredilek.permission-trace-0.1.0.tgz`. With a source checkout you can instead select **Install package from disk** and choose the root `package.json`.
2. Open **Tools → Android → Permission Trace**. Select the AAB or a merged AndroidManifest.xml. **Find project files** looks under Unity's Android release outputs. When you switch bundles, update or clear the other fields. Click **Run scan**, expand the evidence, then use **Save JSON** to keep a baseline for your next build.
3. Filter results by keyword or **Issues only**. Save a local JSON or Markdown report, or copy the Markdown.

The tool is editor-only. It needs no account, network connection or other package. It reads existing files without launching a build or changing the active platform. Use trusted inputs and review exported reports before sharing them. They may contain application, module and file names.

## Screenshots

These captures show the Unity 6 Editor scanning a synthetic Android build. Select any image to inspect the original. The video uses the command-line tool for the release comparison.

| 1. Scan the bundle | 2. Find both sources of CAMERA |
| :--- | :--- |
| [![Four permissions in the bundle, one shared and one absent from the final manifest](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/01-scan.png)](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/01-scan.png) | [![Evidence shows camera-kit and qr-reader declaring CAMERA](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/02-camera-sources.png)](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/02-camera-sources.png) |
| **3. Preview without camera-kit** | **4. Check a skipped permission** |
| [![Preview excluding camera-kit with qr-reader remaining](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/03-preview-without-sdk.png)](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/03-preview-without-sdk.png) | [![RECEIVE_BOOT_COMPLETED appears in the merger log and is absent from the final manifest](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/04-absent-permission.png)](https://github.com/Emredilek/unity-permission-trace/releases/download/v0.1.0/04-absent-permission.png) |

**Try it on your own build.** If a source is missing, [open an issue](https://github.com/Emredilek/unity-permission-trace/issues/new) with the Unity version, the permission name and a minimal synthetic example. Keep private bundles and logs off GitHub.

## Reading the result

| Input | Purpose |
| --- | --- |
| App bundle or manifest | Required. Reads AAPT2 protobuf manifests from all AAB modules, or one plain merged XML file. |
| Merger report | Optional. The release decision log from the launcher module. Repeated source entries are counted once. |
| Matching bundle XML | For AAB source tracing, select the base module XML generated under `intermediates/bundle_manifest/release`. A mismatched package, version or set of base permission scopes withholds attribution. |
| Dependency tree | Optional plain-text Gradle releaseRuntimeClasspath dependencies output. Use a single configuration. |
| Unity library Gradle file | Optional `unityLibrary/build.gradle`. EDM4U comments can link Maven dependencies to Unity packages. |
| Previous JSON report | Optional. Compares additions, removals, module/API bounds, flags and known owner changes within the same application ID. |
| Preview without SDK | Optional exact module or `group:artifact`. Displays other known declarations without removing anything. |

Use files produced together. Matching XML and log coverage are consistency checks, not proof of the files' origin. Attribution is limited to the supplied base-module log. An AAB alone cannot reveal the dependency chain. Gradle substitutions, star abbreviations and custom scripts may obscure ancestors. The preview does not recalculate a dependency graph or predict the result of a rebuild.

Review hints cover a subset of permissions. A declaration does not establish runtime collection, user consent or Play eligibility. Verify behavior on a device and review the relevant policies before editing permission declarations.

## Command line and CI

Run from the source repository with .NET SDK 8 or later. No Unity installation is required for the CLI.

```sh
dotnet run --project Tools~/Scan.csproj -- --input Example.aab --json inventory.json
dotnet run --project Tools~/Scan.csproj -- --project /path/to/game --baseline inventory.json --markdown changes.md
dotnet run --project Tools~/Scan.csproj -- --project /path/to/game --without com.example:adapter
```

Use `--project PATH` to discover Unity Android Gradle outputs under that project, or pass individual files. Explicit flags override discovered values. Choose a clean set of inputs from the same build. `--help` shows the available options. Outputs use new files only.

Exit code **0** means the requested threshold was not reached, **1** means a finding met that threshold, and **2** indicates an input or tool error. The default threshold is `--fail-on error`. Use `--fail-on review` for stricter checks or `--fail-on never` for reporting only. A CI job can use `--markdown` to generate a summary in a new file. Restrict access to reports when working with private games.

## Development

Run `python -B Tests~/test_cli.py` with Python 3.10+ and a recent .NET SDK. Tests build the CLI into a temporary folder and use synthetic inputs. The same C# analyzer is compiled into the Unity Editor assembly. The CLI uses System.Text.Json and the Editor uses Unity's JSON serializer. The automation in this repository tests the CLI. It does not open a Unity project.

For a bug report, provide a small synthetic reproduction, expected output and tool versions. Keep game binaries, credentials, complete logs and unredacted project files private.

## References

[Unity unexpected permissions](https://docs.unity.com/en-us/engine/6000.6/manual/platform-specific/android/developing/testing-and-debugging/troubleshooting) · [Android merger reports](https://developer.android.com/build/manage-manifests) · [AAPT2 schema](https://github.com/aosp-mirror/platform_frameworks_base/blob/master/tools/aapt2/Resources.proto) · [Google Play permissions](https://support.google.com/googleplay/android-developer/answer/16935362?hl=en)
