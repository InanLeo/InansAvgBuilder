# Goldfish Director in the development project

Open **Tools → Goldfish Director** or **工具 → 金鱼综合征 → Goldfish Director** in Unity 6000.3.8f1 after script compilation. Both commands open the same dockable window. The earlier 叙事工作台 menu remains an alias. No scene change, Play, package installation or scripting symbol is required.

## First session

1. Choose the Chinese **Yuri event DEMO** in **剧本**. Press Ctrl+G, enter 25 and press Enter. Select **对白布局 → 右侧竖排**. Drag the text box on the stage and try **预演入场**. Line 26 keeps its own bottom default. Changes to an individual layout are saved to the local layout journal. Use **恢复本句默认** or Unity Undo to remove the override.
2. For a script change, select an editable line such as Yuri 71. Edit the text, choose **应用到草稿**, then **检查差异 → 保存草稿**. Ctrl+S opens review. Recover an existing version with **差异 → 恢复草稿** on the same source. **导出副本** creates a separate script. The inspector, timeline and stage operate on the draft.
3. Open **章节交翻** on a supported Chinese chapter. Review the exclusions and choose **确认并生成章节表** once. Use **引用已有英文…** to inspect reviewed parent pairs. **分组核对未配对…** starts with no suggested pairs selected. Check both originals and the commands before adopting a group. Adopted text awaits review. Segmented lines, markup and language-specific variants may need individual handling. **导出全部**, **导出增量**, **回导核对…** and **双语预演** operate on the local journal. Preserve the original keys, protected spans and CSV receipt. A translation may be missing, stale or unconfirmed.
4. Choose **场景稿 → 导入长稿** to read a UTF-8 or GBK TXT file or the clipboard. Choose **空稿新建**, **插入** or **保守对照**. To compare with existing dialogue, first use **从当前章建立**. Review each group before confirming. Ambiguous matches leave the original rows in place. Set the range, choose two speakers and use **双人轮换**. **仅未分角** preserves prior assignments. Check **差异** and use **保存** in the scene window.
5. In the scene window, select a single image slot or use **在本句前插入画面**. Set the name, dimensions and purpose, then **创建并用于本槽**. **复用** points another slot at that placeholder. Pick a texture in **替换为**, check the framing and choose **仅此槽** or **本稿全部** before **确认替换**. Use Undo or **恢复占位** as appropriate. A placeholder stays local and creates no Resources asset.

## Data and release boundaries

| Location | Contents |
| --- | --- |
| `GoldfishDirector/Scenes` | Saved scene manuscripts, speaker assignments, stable row and card identities and media references |
| `GoldfishDirector/Layouts` | Per-line layout overrides tied to the source edition and mapped owner |
| `GoldfishDirector/Localization` | Chapter journals, translation keys, table snapshots, review states, handoffs and receipts |
| `Library/GoldfishWorkbench` | Local script drafts, export copies, conflict patches and reversible script/map trials |

Preserve the whole chapter journal and back up drafts before clearing Library. No trial workspace, previous approval or user data is imported on installation. Keep editor-generated personal records separate from code changes.

The main project stays on Legacy. Use **演出轨** and **连演** for stage preview. The standard project has no approved isolated input and storage lease. Game View sending, receiving and automatic replay stay closed here. The existing private two-Editor route remains separate at Director `7365f74` with Core `4f5d0d9`. It requires its own matching versions, admission and fresh receipt. Do not add rehearsal symbols to this checkout or move tickets between projects.

**副本试应用**, **应用到新副本** and **副本记录** handle local copies for supported staging edits. **应用预检** reviews local translation candidates. Production script replacement, read-credit migration, registration of live Localization/Addressables content and a runtime switch remain gated by [delivery acceptance](DirectorDeliveryAcceptance.md). The reviewed Editor decoding of English sources can differ from Legacy TextAsset playback. Review the comparison before delivery.

## Installation evidence

The Editor module comes from `7365f74c1632305c81d50fbdad0ac17a17657c5c` on the `7df7ad2` development baseline. The logic projection comes from `2df48ac`. The read-only source, field and map subset of `4f5d0d9` omits recovery, resource publication and runtime session ownership. The ordinary dialogue map still reads Unity text. Authoring checks all nine documents and accepts the separately reviewed LF (`BBED03461D30`) and CRLF (`A0E0E9D59AA8`) map digests. Each record retains its actual byte version. The private route keeps its own exact map pin.

[DirectorAuthoringSmoke.cs](../../Tests/Editor/DirectorAuthoringSmoke.cs) is a batch-only check. With Unity closed, use a temporary copy beside the NarrativeWorkbench folder under `Assets/_Main/Editor`, run the project Editor with `-batchmode -nographics -noaudio -executeMethod Goldfish.Narrative.Editor.DirectorAuthoringSmoke.Run -quit`, and retire only the temporary copy and its own meta. Require `DIRECTOR_AUTHORING_PASS`, exit 0, and unchanged source, player and settings files. Review incidental Unity solution and Addressables serialization separately.

On this checkout the two menu entries opened one window, 37 text sources were available and 1,117 bindings validated. The in-memory Yuri proposal had 163 unique keys. Existing English 71 and 91 resolved, with zero automatic adoption. The probe checked the line 25 frame, line 26 default, line 71 diff and identity, 3,000 imported lines, two speakers, a 320×180 placeholder, a Shot14 replacement and exact undo. Unity also compiled successfully with the check removed. These checks cover Editor APIs. Visible desktop readability, manual input, player builds and actual Game View playback in this checkout were outside the run.
