# Four-chapter Windows route comparison

These files are for disposable projects only. The build method is the one reviewed in `d89415d`. The full probe imports the same journey checks as the Editor and adds a Windows host, separate profiles, review at H163 or N13, and a new game after the ending. It uses the existing `GOLDFISH_ROUTE_TRIAL` symbol through BuildPlayerOptions.extraScriptingDefines. No new project define is saved. No P7 trial types are included.

## Prepare one isolated build

1. Follow [the Windows export instructions](P8WindowsEvidence.md) using runtime revision `0f5045ac2bb338462806b7b58704d0df04ce3aa3`, identical in Assets to `ba8879d`. Use the command-local CRLF options, exclude both user-data folders and their sidecars, reject links and validate the complete 2,292-file tree. There are 234 C# files before adding probes. The only Windows path casing discrepancy observed was `Character Art/tsumugi/Images.meta` appearing under `Tsumugi`. Its normalized Git blob matched the exact source. Reject any other discrepancy.
2. Use a fresh absolute root without spaces containing `Source` and an empty `Player`. Only in this export set the company to `P0Isolation`, a new product beginning `GoldfishP8Route` and a corresponding private Standalone identifier. Check that the LocalLow folder and matching player and Editor HKCU keys do not already exist. Do not copy, clear or reuse another profile. Run [P8SourceInputs.ps1](P8SourceInputs.ps1) before adding probes and capture its 246 rows. The exact map and all nine reviewed resources must match. Do not normalize a failed edition.
3. From the diagnostic test revision, copy [BuildRoutePlayer.cs](Editor/BuildRoutePlayer.cs) to `Source/Assets/Editor` and [RoutePlayerProbe.cs](P8FullDemo/RoutePlayerProbe.cs) and [YuriJourney.cs](Editor/YuriJourney.cs) to `Source/Assets`. Run the following from the repository root, substituting the private paths. The six modified sources in the exported copy have exactly eleven test sites. They observe commands (including rejected commands), cues, text, waits and speaker timing, and redirect storage. No call assigns a cursor or replaces a presenter.

```powershell
$source = Join-Path $root Source
./Tests/ResumeProbes.ps1 -Project $source -YuriRoute -PlayerRoute
$inputs = @(./Tests/P8SourceInputs.ps1 -Source $source)
if ($inputs.Count -ne 249) { throw 'Unreviewed inventory' }
$inputs | Export-Csv "$root/inputs.csv"
```

4. Repeat the inventory comparison before launch. With no other heavy build active, use the installed Unity 6000.3.8f1 hidden with `-batchmode -nographics -quit -projectPath <source> -buildTarget StandaloneWindows64 -executeMethod BuildRoutePlayer.Run -logFile <root>/build.log -job-worker-count 2`. Write the actual commit, define, PID, exitCode and duration in seconds to `build-result.json`. Do not change the renderer or package dependencies. Confirm the private identity, player assembly, inventory and Addressables using the read-only verification gate. Keep the verified hashes for launch comparison.

```powershell
./Tests/P8DemoPlayerEvidence.ps1 -Root $root | Set-Content "$root/verified.json"
foreach ($locale in 'zh-Hans', 'en') {
    foreach ($owner in 'runner', 'legacy') {
        ./Tests/P8DemoLaunch.ps1 -Root $root -Locale $locale -Owner $owner
    }
}
./Tests/P8DemoPlayerEvidence.ps1 -Root $root -IncludeJourneys
```

## Interpretation

The launch helper is only for a trusted local build from this source. It uses a hidden D3D11 batch player with audio output disabled and a fresh GUID root per run. It refuses to overwrite an existing result. Compare actual entry owner, locale and restart locale separately. The harness uses direct system inputs, completion of typewriter text and accelerated game time. Returning to the menu may reset the locale. That new game's identity cannot establish coverage in the language of the previous session.

The checks compare the ordered [Editor journey contract](YuriJourney.md#four-chapter-ending-and-sparse-history) in a single Windows executable using both schedulers. They do not test interactive human pacing, audible mix, a production build without probes, player restoration of an old slot, or P7 candidate restoration. Keep the legacy default and the old reader.

## Observations on 2026-12-26 UTC

The first 459-second build returned zero but had no Addressables directory. Its separate player compilation lacked the diagnostic define and reported CS0400 for unguarded references to YuriJourney. That output was retained as a failed attempt and never launched. After restoring and checking all 246 original inputs, the instrumentation was scoped to Editor or the Windows trial, with original statements used in the content build. All 249 inputs were checked again. Reusing the isolated import cache, the rebuild took 64.70 seconds. It reported 2,122,422,395 bytes, zero errors, nine bundles, catalog `fbb379b58e91eec30a4c1efa2c14b84f` and 153 managed assemblies without Editor assembly references. The tested executable used the earlier runtime pin, before the separate TextArchitect teardown patch.

| Locale | Actual owner | Seconds | Checks | Commands | Segments | Prompts | Errors | Warnings |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| zh-Hans | legacy | 44.70 | 2093 | 712 | 790 | 560 | 4 | 1 |
| zh-Hans | runner | 50.03 | 1812 | 712 | 790 | 560 | 0 | 5 |
| en | legacy | 47.86 | 2096 | 711 | 792 | 561 | 5 | 349 |
| en | runner | 52.29 | 1815 | 711 | 792 | 561 | 0 | 354 |

All four processes reported Direct3D 11 on an RTX 2080 Ti, exited zero, used separate empty roots and left no slots. The comparator matched **2,093 Chinese and 2,092 English ordered observations**. Counts include the automatic prompt at Yuri 30.1. The legacy errors and corresponding version-scoped diagnostics are itemized in [the journey contract](YuriJourney.md). Warnings remain, including repeated English glyph messages. An exit code alone cannot certify parity.

Both schedules restored the sparse history view, preserved 99 previous records on the next append, displayed the 3840×2160 muted video with a decoded frame, retained the Chinese video at 297 or replaced it with English Shot74 at 294, then released the old target by Shot77. All four took the ending confirmation, returned Home and opened a fresh Chinese game with the same selected scheduler, advancing 3→7 with one history entry. The main and backup ledger hashes matched within each language pair. Neither the selected language of a prior session nor user input timing can be inferred from the restart alone.

| Evidence | SHA-256 |
| --- | --- |
| Final input inventory | `1996EDE10BDA022570EB2488D775D6722E06287E71F9A400B2FFBD4C581A5D66` |
| Build log | `14A24D8C7B6DE083EC78F35EEC9277092B5A79C63930D23F6C5E50D36C279B04` |
| Assembly-CSharp.dll | `CA9C98BB0E1CAC7EDAC45FE03C3C824E5EB6E8C976A9D84D5A8FB3039F25C2BB` |
| zh-Hans legacy log | `395AB98679037F314954FAC0ACE2E843988103B35A6DAA58F6D78FD07652FEC2` |
| zh-Hans runner log | `5C9A55DA0F3124BB31138053574434E80900456E771615C04CEA21DDF5C4DD8F` |
| en legacy log | `6B1B2D5D42183800AD612441B57821B1C34146482124FB194414E2561ACAD504` |
| en runner log | `8A68509CDE0117B1FB9C0E9541C7CDCBEA7176061952187B155BF1942B3E1F0A` |
