# Luna Patcher · TCL Edition

This Windows tool fixes a game launch issue in Amazon Luna for Android TV on the **TCL 43A400Pro**. Luna asked the Realtek video decoder to start at 4K for a 1080p H.264 stream, sending the player back to the profile selection screen. The patch starts the decoder at the resolution negotiated with the Luna server and keeps low-latency mode enabled.

**Tested with Amazon Luna `1.14101.0018.0-release` (version code `141001810`) on Android TV 12.**

## Patch and install the APK

1. On a Windows 10 or 11 x64 PC, extract `LunaPatcher-TCL-Windows-x64.zip` and open `LunaPatcher.exe`. The ZIP includes Java, Apktool and Uber APK Signer.
2. Click **Parcourir…** (Browse) and select your Amazon Luna APK for Android TV. **You can keep the original APKMirror filename**, including spaces, accented characters and parentheses.
3. Leave **Adapter le décodeur à la résolution négociée (TCL)** (use the negotiated resolution) checked. Click **Créer l’APK signé…** (Create signed APK) and choose where to save it. The patcher works on a copy, signs the output and verifies its signature.
4. Install the signed APK on your TV using your usual sideloading method. If your PC is already connected to the TV over ADB, run the command below from the folder containing the signed APK. Replace `TV_IP` with your TV’s IP address and use the output filename you chose.

```powershell
adb -s TV_IP:5555 install -r "LunaPatched.apk"
```

Android requires updates to use the same signing certificate as the installed app. Uber APK Signer uses the Android debug key from your Windows profile if available, with its bundled test key as a fallback. Keep the same key for future updates. If Amazon’s signature conflicts with the patched APK, uninstalling the existing app clears Luna’s local data and you’ll need to sign in again. [Android app signing documentation](https://developer.android.com/studio/publish/app-signing)

## Compatibility

| Feature | Details |
| --- | --- |
| Negotiated resolution | The patcher checks the SHA-256 hash of each 32-bit or 64-bit ARM decoder library before modifying it. It reports an error if the library differs from the known versions for Luna build `141001810`. |
| Low-latency filter only | Clear the TCL checkbox to apply only the community codec filter. This mode works with Luna versions whose codec selection method the patcher recognizes. |
| TV tested | TCL 43A400Pro with a Realtek RTD2875P and 32-bit ARM. The decoder started at 1920 × 1080 at 60 Hz in low-latency mode. The stream switched to 720p and back to 1080p, and gameplay was confirmed on the TV. |

The resolution patch changes `VideoPipeline::applyServerChannelConfig` in `libDCVClient.so`, just before it creates the `VideoDecoder`. When both negotiated dimensions are nonzero, the decoder uses the stream width and height. If either is zero, it falls back to the display dimensions.

## Build from source

To add this edition to a fork, extract the contents of `LunaPatcher-TCL-sources.zip` at the repository root and merge the README if needed. To build on 64-bit Windows with .NET Framework 4.8, run the following command in PowerShell from the repository root.

```powershell
.\build.ps1
```

On the first build, the script downloads the pinned tool versions and checks their SHA-256 hashes. It compiles the C# source and creates the Windows and source ZIPs in `artifacts/` using an explicit list of files for each. The packaged patcher runs offline.

## Command-line usage

From the extracted Windows package, pass the path to your APK and a new output filename. The command runs the same steps as the graphical interface. Piping the output to `Out-Host` makes PowerShell wait for the patcher to finish.

```powershell
.\LunaPatcher.exe --patch ".\Amazon Luna (TV).apk" ".\LunaPatched.apk" | Out-Host
```

To apply only the low-latency filter, add `--latency-only` after the output filename.

## Run the smoke test

Extract the Windows package into a `portable/` folder at the repository root. Run the test from that root and pass the path to your own copy of the universal Amazon Luna APK for version code `141001810`.

```powershell
.\tests\smoke.ps1 -Patcher .\portable\LunaPatcher.exe -Apk ".\Amazon Luna (TV).apk"
```

## Credits

mocelet developed the low-latency codec filter, and CloudGCouch brought it to the original Windows patcher. This community edition adds the TCL resolution fix and includes the source for its new Windows interface. [CloudGCouch’s Luna Patcher](https://github.com/CloudGCouch/Luna-Patcher) · [mocelet’s codec patch](https://gist.github.com/mocelet/50d2f8ed391724b8f67a1478992fccea) · [Bundled components and notices](THIRD-PARTY.md)
