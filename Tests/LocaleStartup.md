# Main Menu startup locale

## Contract

[LocalSelector](../Assets/Localization/LocalSelector.cs) still uses the Main Menu's serialized Simplified Chinese default. Start binds the two uGUI buttons and the locale listener in the original frame. The selector shows the requested button immediately. A new request replaces any pending default or older click. The actual locale assignment waits for the current Localization 1.5.8 initialization to succeed. An already selected locale requires no assignment. No synchronous wait, disabled button, new startup selector or global manager is introduced.

Changing locale releases the initialization operation and invalidates preloaded tables in this package. Reassigning during initialization caused the original asset preload to fail, even when a replacement operation subsequently succeeded. The selector now checks the active operation only while a request is pending. A failed operation drops the request and keeps the current selection. Stale change notifications do not overwrite a newer selection. Disabling the component removes its listeners and cancels the pending request. Re-enabling reflects the active locale without reissuing the startup default. An assignment already started is owned by Localization.

No changes to authored locales, localization tables, package versions, scene assets, menu transitions, progression, save readers or preference storage. A language request remains local to the menu. Confirm first paint, keyboard focus, immediate New Game and a return to Main Menu visually before release. The requested icon can precede localized content during cold initialization.

## Reproduce in disposable copies

1. Use Windows, Unity 6000.3.8f1 and the locked packages from `b5caf582c4ddd2c5c02b9d60755de9190be43ae4`. Use `git -c core.autocrlf=true -c core.eol=crlf archive` to export only Assets, Packages and ProjectSettings to new directories. Exclude Assets/Appdata, Assets/gameData, both sidecars, logs, Library, saved slots and all other probes. Check for links. Assign each copy a fresh company prefixed `P8TraceB5caf58`, product prefixed `GoldfishTrace` and matching unique Standalone identifier. Ensure player and Editor preference keys and LocalLow roots are unused.
2. Copy [P8ColdLocaleProbe.cs](P8ColdLocaleProbe.cs) to the Assets root of each copy. Use the original selector for Baseline and the changed selector for Fixed. Compare all script hashes before import. Only LocalSelector.cs should differ. Build to empty, separate Player folders with the installed Unity Editor, hidden, using `-batchmode -nographics -quit -projectPath <source> -buildTarget StandaloneWindows64 -buildWindows64Player <output>/Trace.exe -logFile <fresh-log> -job-worker-count 2`.
3. Check the process exit, build result, Addressables output, app.info, assembly and presence of the automatic exit probe before running either diagnostic build. Use `Start-Process -WindowStyle Hidden -Wait -PassThru` from the respective player directory with `-batchmode -nographics -noaudio -logFile <fresh-log>`. Run once without language arguments, then in separate processes with `-language=en -p8observe` and `-language=zh-Hans -p8observe`. Processes for a given build share its private diagnostic settings only. The passive control makes no localization query during the first four seconds. The first sampled operation in an observed run can already be a replacement. Check earlier errors separately from the settled-table exit code.
4. After the player checks, copy [LocaleMenuTrial.cs](Editor/LocaleMenuTrial.cs) to each project's Assets root. Use hidden Editor arguments `-batchmode -nographics -noaudio -job-worker-count 1 -projectPath <source> -logFile <fresh-log> -executeMethod LocaleMenuTrial.Begin` without `-quit`. Repeat with `-earlyLocale`. The trial enters Play from the real Main Menu in the copy. Same-frame uGUI event dispatch stresses request ordering. Separate Input System mouse events test the menu route through its actual UI module and button hit targets. The tests create no foreground window or OS input.

## Evidence


Results on 2026-12-26 UTC. The disposable evidence root is `G:\Inan\InanProject\Goldfish-Locale-b5caf58-0626`. Both diagnostic builds used the same archive (`5176F6E02857ED1B995011DC43A22859DCCDBF8EC68862E2434410BF8F9DF12A`), separate private application identities and the same passive probe (`7CB887E215B9760F3FE4258A2D17F39BA64347B3C6781F3398E5E71D63E657EF`). The sole difference in 230 source script hashes was the selector. These are raw file SHA-256 values for these copies. Keep future review or build evidence tied to its own exact map and edition bytes.

| Item | Baseline | Fixed |
| --- | --- | --- |
| LocalSelector.cs | `5BD1241BD8F4E6ADA368754F543770B30E7646E0EFD927D94CDC8C8D89483B94` | `8DA3628DF30255E5EE883CA560765F9500F68B61A47046DCA3E54997E00EA3B9` |
| build.log | `6B853A109FF271CED61E639AF4B618EF796D15540A960B6C2F60B637C90BCC35` | `99855A5E8956AFE1D59BA0E1AF98924596ADDC19A7F3570F46545A989D3385CD` |
| Shipped Assembly-CSharp.dll | `8E1F329CD29D5F5853C97D8C3A8BA530966891A843D5E756D86300DE37468C23` | `FCB0BD497FAE63C55404C49E5B88E6ED082C255E62F781A27EE770DE9CD96986` |
| Build exit and elapsed seconds | 0, 464.51 | 0, 510.95 |
| Addressables seconds | 19.17 | 21.969 |

Both players contain two scenes, nine bundles, the same catalog `fbb379b58e91eec30a4c1efa2c14b84f` and 153 managed DLLs with no detected Editor assembly references. No added build diagnostic category. Existing hierarchy add-on warnings, missing scripts, CRT shader warnings and video timestamp notices remain. Each folder includes inputs.csv, build-result.json, build.log, evidence.json, cold-results.json and cold-*.log. Editor tests were added only after these builds.

| Cold process | Baseline first sample / preload errors | Fixed first sample / preload errors |
| --- | --- | --- |
| Passive default | unobserved / 1 | unobserved / 0 |
| en | zh-Hans / 1 | en / 0 |
| zh-Hans | zh-Hans / 0 | zh-Hans / 0 |

All six exited 0 at the settled gate. Both failing logs contained `OperationException : Failed to initialize localization, could not preload asset tables.` In the English control a matching argument was found but the sampled operation was already Chinese and reported success at frame 19. Fixed English initialization succeeded at frame 51, Chinese at frame 35. After four real seconds each run had selected zh-Hans, successful asset and string preloads and its three Chinese tables already cached. In Fixed the English tables loaded on demand. All 36 explicit requests succeeded with RawImage 5, UIStringTable 32 and DialogueLocalTable 529 zh-Hans / 527 English. No slot was produced.

**Independent repeat on the same Fixed binary.** Verify the assembly, catalog, app.info and Trace.exe (`F61ED9E47D8B8211C7BCC4E6601516B1297473775C4AC3FD61D49754C78E8A3A`). Repeat all three launches with `-p8observe`, including default. See Fixed/clock-results.json and clock-*.log. Frame 1 was en, en and zh-Hans respectively. Initial operations succeeded at frames 53, 46 and 30. All three settled to Chinese at four real seconds, passed 18 table requests, recorded zero errors and exited 0. No Windows rebuild.

**Editor trials.** Both variants used the same wall-clock harness (`C27E921E3E8EB53602559AD39C6A778789274DA90F431B8D26FFA6BF99C53CDA`). The first trial used an invalid 360-frame bound. The active locale already matched, but its initialization event came at frame 373. The final harness allows ten real seconds per transition and still requires successful initialization, cached tables and correct button sprites.

| Main Menu log | Exit | Failed checks / total | Preload errors |
| --- | --- | --- | --- |
| Baseline/baseline-menu-normal.log | 2 | 6 / 35 | 2 |
| Baseline/baseline-menu-early.log | 2 | 7 / 41 | 4 |
| Fixed/fixed-menu-clock.log | 0 | 0 / 35 | 0 |
| Fixed/fixed-menu-input.log | 0 | 0 / 41 | 0 |

The original interrupted a pending operation and retained listeners while disabled. Each fixed run covered rapid reversal, cancellation, re-enable and two mouse clicks with one locale event per settled pointer click. A delayed English event can still arrive after Chinese is selected during a rapid reversal. The selector ignores that obsolete event. This check does not assert ordering for other subscribers. The existing UnityEditor.Search.SearchDatabase ArgumentOutOfRangeException appeared in both variants. Headless tests observed the two 640×480 button hits with focus false. No window, pixel, audio or human acceptance claim.
