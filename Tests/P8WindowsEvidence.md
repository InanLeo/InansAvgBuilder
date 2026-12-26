# Windows player gate at `ad3dc1e5040bff602958cde76fc30d36612f1783`

Use Unity 6000.3.8f1 with the existing Windows x64 Mono toolchain. The two builds are disposable, non-development copies. Only the second copy contains [P8ColdLocaleProbe.cs](P8ColdLocaleProbe.cs). Neither build is a release artifact. Keep player and Editor logs, inputs and outputs outside live projects.

## Reproduce

1. Verify the pinned commit. Inspect `git ls-tree -r` on Assets, Packages and ProjectSettings and reject symbolic links and submodules. Create fresh absolute folders with no spaces for the gate and its diagnostic copy. Use a separate new company, product and Standalone application identifier for each. Check that the corresponding LocalLow and HKCU player and Editor identities are absent. Never reuse a player's configuration.
2. Use the following export once from the repository. Set `$archive` to a new absolute path outside the repository. Use PowerShell 7.4+ and the .NET tar reader for Unicode filenames. On this host Windows tar reported unreadable filenames during listing. Extraction stopped before any partial project was opened.

```powershell
$pin = 'ad3dc1e5040bff602958cde76fc30d36612f1783'
git -c core.autocrlf=true -c core.eol=crlf archive --format=tar --output=$archive $pin Assets Packages ProjectSettings `
    ':(exclude)Assets/Appdata' ':(exclude)Assets/Appdata.meta' `
    ':(exclude)Assets/gameData' ':(exclude)Assets/gameData.meta'
if ($LASTEXITCODE) { throw 'Export failed' }
```

3. Verify archive membership against the same Git tree minus the excluded directories and sidecars. Extract separately with `[System.Formats.Tar.TarFile]::ExtractToDirectory($archive,$source,$false)` into each fresh `<root>/Source`. Expect 2,280 files, 228 C# sources, no Library or test probes and no `.vns` files. In the copies only, update `companyName`, `productName` and the Standalone identifier in ProjectSettings/ProjectSettings.asset. Use the prefixes `P8Win` and `GoldfishP8Win` for the clean build, `P8Trace` and `GoldfishTrace` for the diagnostic build. Only in the latter copy add the probe to the Assets root. Unity generates its temporary sidecar.
4. For each root, set `$source`, `$base`, `$unity` (full Editor executable path), `$name` (`GoldfishP8` or `Trace`) and `$old` (historical build.log beside the matching Player/GoldfishA_Data output). Require an empty `Player` folder, no existing log and sufficient RAM. Reserve RAM and avoid competing heavy builds. The source export may resolve existing locked packages in Unity. Do not install packages or change the renderer.

```powershell
$log = Join-Path $base 'build.log'
$exe = Join-Path $base "Player/$name.exe"
$ErrorActionPreference = 'Stop'
$inputs = @(./Tests/P8SourceInputs.ps1 -Source $source)
$inputs | Export-Csv -NoClobber -LiteralPath "$base/inputs.csv"
$p = Start-Process -WindowStyle Hidden -Wait -PassThru -FilePath $unity -ArgumentList @(
    '-batchmode','-nographics','-quit','-projectPath',$source,'-buildTarget','StandaloneWindows64',
    '-buildWindows64Player',$exe,'-logFile',$log,'-job-worker-count','2')
[pscustomobject]@{commit=$pin; pid=$p.Id; exitCode=$p.ExitCode} |
    ConvertTo-Json | Set-Content -LiteralPath "$base/build-result.json"
./Tests/P8WindowsEvidence.ps1 -Root $base -BaselineLog $old -Diagnostic:($name -eq 'Trace') |
    Set-Content -LiteralPath "$base/evidence.json"
```

5. [P8WindowsEvidence.ps1](P8WindowsEvidence.ps1) inspects managed PE metadata without loading player code. It checks the build markers, input script hashes, Editor compilation, Bee player compilation, packaged assembly, scene files, local catalog and nine bundles. Review the actual diagnostics, including import messages outside the filtered categories. Keep the full logs. The script expects the c3a8d5c baseline bundle directory beside its build log. Binary hashes identify particular outputs, without implying deterministic builds.
6. Do not start the uninstrumented player. For the diagnostic copy verify its evidence report, `app.info`, binary hashes, dedicated identity, absent game settings and unused player profile first. In its Player directory run only the hidden diagnostic player with `-batchmode -nographics -noaudio -logFile <fresh absolute log>` using PowerShell `Start-Process -WindowStyle Hidden -Wait -PassThru`. Repeat in fresh processes adding `-language=en -p8observe` and then `-language=zh-Hans -p8observe`. Record each exit code. These processes share only the private diagnostic identity. Do not interact with windows or change system sound settings.
7. The passive control waits four real seconds before touching localization. The two instrumented starts sample the active handle on the probe's first frame. Observation timing can differ from the ordinary selector's Start. The probe never assigns a locale. It logs cached tables before explicit queries and exits automatically. A zero diagnostic exit means the expected Main Menu and settled Chinese locale, preloads and six table counts were available. Inspect earlier errors and later shutdown separately.

## Exact Windows input gate

Use [P8SourceInputs.ps1](P8SourceInputs.ps1) in the same terminating-error script as the build command above. Verify archive paths against the pinned tree, including case, before extraction. Reject links and any duplicate file under Windows path comparison. Set Git conversion for this command only. For these Windows builds the exact DialogueSegmentMap.txt SHA-256 is `A0E0E9D59AA89264189188EEF4415672AD5B12744643810759B16E8F1AC95970`. The gate reads the nine resource keys and edition digests from that map. It checks each file under Resources using its raw bytes, including the isolated Load2 fixture. A missing file or digest mismatch stops execution before Start-Process and names the affected path. No partial input inventory is returned. The report rechecks the map and all nine files after import and requires a single matching pre-build row for each.

Run [SegmentIdentity.ps1](SegmentIdentity.ps1) separately for [ChapterCoverage](ChapterCoverage.cs), identity and resolver checks. The LF review digest `BBED03461D303B480A5B6A48C504ABD5332A369A9484AFA77B09F8C7E1041D6E` is useful for the existing content check. It does not approve a different raw review version. Keep review and resume evidence bound to the actual map version. See [LegacyContracts](../Docs/Development/LegacyContracts.md) on exact imported bytes. One unreviewed edition can invalidate the shared mapping. A prior ledger may still exist while skip credit is unavailable. New map bytes require fresh review. Do not rewrite files, ledger data, checkout settings or runtime identity rules to pass this gate.

### Preflight evidence, 2026-12-26 UTC

Run `./Tests/P8SourceInputsTrial.ps1 -Root <new-absolute-directory> -Pin <full-commit>` from PowerShell 7.4 or newer. Each run exports small Windows and LF archives and creates disposable variants in the requested root. It never launches Unity. The six tested pins below each passed the map and all nine editions. Each also rejected four controls before publishing inputs.csv. LF reported ten mismatches. An English Natasha-only LF swap, a map-only LF swap and a missing English Natasha each reported one path. The English file changed from `96FE5D454C26…` to `5CA8171EB16E…` while Yuri stayed identical. The configuration remained unchanged.

- `ad3dc1e5040bff602958cde76fc30d36612f1783`
- `e0e26f7a6f2dec450f75bf5b2bff44c3dcd364ca`
- `861958a4ce1c3ea8ce184f641172b1aa2fb58b00`
- `f4ccb56d3ca3722347e7375b6be64c24a2e95857`
- `b5caf582c4ddd2c5c02b9d60755de9190be43ae4`
- `c94b5acc3017faa6f7374b3d877c24b84cbf1a51`

Evidence is under `G:\Inan\InanProject\GoldfishP8Preflight-0649-<short-pin>`. A separate complete export of ad3dc1e in the sibling `-full` directory reproduced the clean tar hash below. The tar commit and all 2,280 entry names matched Git exactly. Windows retained all files without collisions. A shared parent directory appeared as Tsumugi for the archived `Character Art/tsumugi/Images.meta`. The new inputs.csv SHA-256 is `1B62DB64FE31785939E7712440CE5B0225B00DB5EC5315DA759C629A62F13B79`. All 233 historic path/hash pairs matched. Seven more editions bring it to 240 rows, including 228 scripts and two package files. This was an offline export and verification run. Recheck Unity imports and the packaged player alongside the next build.

The historical builds below recorded the map and two Yuri editions only. Use the original verifier from `65083bd` to reproduce those reports. The revised verifier correctly rejected the partial historical inventory. Never fill in missing pre-build evidence after import.

## Evidence
### Clean export

Evidence lives outside Git in `G:\Inan\InanProject\Goldfish-P8-Win-ad3dc1e-0600`. The immutable input tar SHA-256 is `C2BCE845456D21C85FB20126587251A2C924AA01A673011D51ED0E423832C2A2`. The clean export used `P8WinAd3dc1e0600/GoldfishP8Win0600` and `com.p8winad3dc1e0600.goldfishp8win0600`. The process ran for 512.66 seconds and exited 0. See `build-result.json`, `build.log` lines 8779, 17127 and 17153 and `evidence.json`. All 228 source script hashes and recorded package and dialogue inputs matched before and after. The clean player was never launched. Its settings directory, player registry key and appdata directory remained absent.

| Artifact | SHA-256 |
| --- | --- |
| build.log | `9397EB3F00751A23FED22E39C777DB51D625C40E0C5B65436D601B0CF0358E44` |
| GoldfishP8.exe | `F61ED9E47D8B8211C7BCC4E6601516B1297473775C4AC3FD61D49754C78E8A3A` |
| UnityPlayer.dll | `B9F19AEF68D27042174D130D05681B92A87F4842E206CB6693805B45C092872E` |
| Managed/Assembly-CSharp.dll | `EDFC36A597D6A6723EBACA7863151433145CD69F5D1E0B373EA55783242BFD9C` |
| level0 | `7925F736443813DD96BF2F4004623871DEA3A0814185F976653F648361FEDB5E` |
| level1 | `BDFF1A57896B2CC352834035AD39134BF36AC2798D3DB781237AE24BACD4D63E` |
| StreamingAssets/aa/catalog.bin | `BFA0DFEEE10AD50E1D141E3F73D86AE43077A81DE3317D31846B4292660090E5` |

The Windows player response file lists the 11 Stage sources and StoryRunner.Resume.cs. It defines UNITY_STANDALONE_WIN and omits UNITY_EDITOR. Editor metadata contains StoryRunner, ResumeCandidate, ResumeMemory, ResumeReadback, ResumeScratchStore and StageState. Both the Bee player assembly and shipped game assembly contain 280 type definitions, including ReadLedger, DialogueSegmentMap and the legacy VNGameSave. Neither has the trial types or an Editor assembly reference. No direct UnityEditor or .Editor references were found across the 153 packaged managed DLLs. The Windows build therefore exercises the production path. It cannot prove P7 resume, review, binding integrity or a P8 cutover.

### Historical comparison

Compared with `Goldfish-A-c3a8d5c-1810/build.log` (SHA-256 `4302D2D4C495E73C089E1137EDAFE62F3AEE79BA3A4C8B82087B3E353852CB3E`), all 13 output files under StreamingAssets/aa matched byte for byte, including nine bundles. The local catalog hash was `fbb379b58e91eec30a4c1efa2c14b84f`. Addressables reported success after 19.631 seconds. The initial P0 CanvasGroupController CS0234, Addressables SBP failure and URP Compatibility Mode exception did not recur.

- The same five distinct C#, missing script and shader diagnostics occurred six times. CS0618 in StyleHierarchy.cs appeared twice (2345, 2359). Missing scripts remained on Game Scene/GameObject (8981) and NewChapter.asset (11856). CRT division by zero persisted at shader lines 256 and 616 (9371, 9376).
- Both logs have one H.264 timestamp warning for Fantasy Landscape, 30 unresolved System.Numerics field messages in the coverage package and one licensing access-token message. Four baseline thread abort warnings were absent in the clean run.
- The Git export adds 24 empty-directory notices, three per directory. Eight tracked folder sidecars had no tracked contents beneath them. Windows matches `Tsumugi` and `tsumugi` in the prefab and Images sidecar paths. This casing difference already exists at `c3a8d5c`. No asset was renamed.

### Scoped follow-up compiler check

The direct child `270b6f197640078f6c6e0a0f4ae01999d8bb5aa6` changes four C# files and adds a matching sidecar under Assets. All four scripts are wholly enclosed by UNITY_EDITOR. For an offline comparison, copy the original player's `Source/Library/Bee/artifacts/1900b0aP.dag/Assembly-CSharp.rsp` twice outside the export. Remove the output, reference-output and portable debugging switches. Add `/debug-` and separate output paths ending in Assembly-CSharp.dll. For the second run only, substitute the child blobs for ConversationManager.OpeningTrial.cs, StoryRunner.Resume.cs and ResumeReadback.cs and append ResumeSaveRequest.cs. Verify each exported Git blob hash. Run Unity's bundled Roslyn compiler from Source with the original references, generators and Standalone defines.

Both processes exited 0. The two no-debug assemblies in `CodeOnly-270b6f1` had the identical SHA-256 `8917411721A42B713F12CA62255B04F3976C7042495C4FE692C2708907E96EB4`. This comparison is separate from the packaged binary hashes. The child was neither built into a player nor scene-tested here. QA `9e5b3da` demonstrated the disabled Asako body renderer defect at the original pin. A successful production build does not clear that Editor trial defect.

### Diagnostic player

The fresh `Diagnostic` subdirectory used `P8TraceAd3dc1e0600/GoldfishTrace0600` and `com.p8tracead3dc1e0600.goldfishtrace0600`. The build took 518.95 seconds and exited 0. Its Addressables build took 21.623 seconds. The probe was present in this player's assembly only. All 229 input scripts matched, the same diagnostic categories recurred and the 13 Addressables outputs matched the historical baseline. The EXE hash matched the clean launcher, while the diagnostic Assembly-CSharp.dll hash was `A1CE387D55545D99D786B7C0E52C366222C5A860BF82F848260C81D4F527B577`. Diagnostic build.log SHA-256 was `9560332643279350012D1FF8EAC4C3006966624E9805C05192A938601E39652D`.

All three fresh processes reached Main Menu with batch mode true and graphics Null. Each exited 0. The observed preloading failure remains open.

| Log | Launch | Early observations | Four-second observation |
| --- | --- | --- | --- |
| cold-default.log | Passive, no language argument | Asset table preload failure, line 28 | zh-Hans selected, both languages cached |
| cold-en.log | `-language=en -p8observe` | English argument matched at line 27. First sample already zh-Hans. Asset table preload failure at line 30 | zh-Hans selected, both languages cached |
| cold-zh-Hans.log | `-language=zh-Hans -p8observe` | Chinese argument matched, no preload error | zh-Hans selected, only zh-Hans cached |

The sampled handle completed successfully in both observed runs. The probe's `initial` label means its first sample. It did not observe the original English handle before the selector switched. The P0 timing experiment at `b19954e` independently linked this symptom to replacing an in-flight operation. LocalSelector.cs was unchanged between the two pins. The earlier headless teardown ArgumentNullException did not appear in these runs.

All 18 explicit table queries succeeded. RawImage returned 5 entries per language, UIStringTable 32 per language and DialogueLocalTable 529 Chinese and 527 English. Each run wrote only the diagnostic player's own vnconfig.cfg in gameData as reported in its log. No diagnostic slot folder appeared. See `Diagnostic/cold-results.json` for per-process IDs, exit codes and log hashes. Logs persist alongside the output, separate from the live Editor and user data.

**Limits.** No visible English or Chinese menu, language button, rendered dialogue, video decoding, audio, focus, save, reload or player input was tested. Direct table availability does not establish UI correctness or translation parity. No production source, data or build configuration was changed.
