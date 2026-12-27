using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CHARACTERS;
using DIALOGUE;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Goldfish.Narrative.Editor
{
    // A receipt binds one reviewed route to imported assets and P4's actual projection.
    // It never authorizes an unreviewed command, a new identity or a path through a choice.
    internal sealed class WorkbenchRouteEvidence
    {
        private readonly StringBuilder body = new();
        private readonly Dictionary<string, string> imports = new(StringComparer.Ordinal);
        private readonly StringBuilder bindings = new();
        internal IReadOnlyDictionary<string, string> Imports => imports;
        internal string BindingVersion => WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(bindings.ToString()));
        internal string Proof => body.ToString();
        internal string Version
        {
            get
            {
                using var sha = SHA256.Create();
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(Proof))).Replace("-", "");
            }
        }

        private static void Require(bool ok, string reason)
        {
            if (!ok) throw new InvalidDataException(reason);
        }

        private void Add(params object[] values)
        {
            int start = body.Length;
            Append(values);
            bindings.Append(body, start, body.Length - start);
        }

        private void Append(params object[] values)
        {
            foreach (var value in values)
            {
                string field = value is float number ? number.ToString("R", CultureInfo.InvariantCulture) :
                    Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
                body.Append(field.Length).Append('/').Append(field);
            }
            body.Append('\n');
        }

        private void Asset(Object item)
        {
            if (!item || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(item, out string guid, out long local))
                throw new InvalidDataException("资源身份不明，无法试演。");
            string path = AssetDatabase.GetAssetPath(item);
            Add(item.GetType().Name, item.name, guid, local);
            if (imports.ContainsKey(path)) return;
            Require(!EditorUtility.IsDirty(item) && File.Exists(path) && File.Exists(path + ".meta"),
                "资源尚未保存或已丢失 · " + path);
            string hash = AssetDatabase.GetAssetDependencyHash(path).ToString();
            imports.Add(path, hash);
            Append(path, hash);
        }

        private static string FileHash(string path)
        {
            using var file = File.OpenRead(path);
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "");
        }

        // Include disk evidence on the slow, explicit edition path. An importer
        // can still report the previous object and hash before the next refresh.
        internal string ContentProof()
        {
            var result = new StringBuilder();
            foreach (string path in imports.Keys.OrderBy(p => p, StringComparer.Ordinal))
                result.Append(path).Append('|').Append(FileHash(path)).Append('|')
                    .Append(FileHash(path + ".meta")).Append('\n');
            return result.ToString();
        }

        // The runtime takes the first name OR alias in asset order. A later match
        // with a valid prefab can still silently change a previous review.
        internal static string Resolution(CharacterConfigSO roster, string name, out CharacterConfigData selected)
        {
            Require(roster && roster.characters != null && !string.IsNullOrWhiteSpace(name), "角色配置不可用。");
            var matches = roster.characters.Where(item => item != null &&
                (string.Equals(item.name, name, StringComparison.CurrentCultureIgnoreCase) ||
                string.Equals(item.alias, name, StringComparison.CurrentCultureIgnoreCase))).ToList();
            Require(matches.Count > 0, "无法确认角色或别名 · " + name);
            selected = roster.GetConfig(name, false);
            Require(ReferenceEquals(selected, matches[0]), "运行时与角色配置的解析结果不一致 · " + name);
            return string.Join(" → ", matches.Select(item => $"{Array.IndexOf(roster.characters, item)} · {item.name} [{item.alias}]"));
        }

        // Character.cs activates only the cloned root before looking for
        // Animator. Little Tsumugi is authored with an inactive prefab root.
        // Inspect eligible descendants without activating the source asset.
        private static T AfterCreation<T>(Transform root, Transform parent) where T : Component
        {
            bool Eligible(T component)
            {
                for (var node = component.transform; node != root; node = node.parent)
                    if (!node || !node.gameObject.activeSelf) return false;
                return true;
            }
            var matches = parent.GetComponentsInChildren<T>(true).Where(Eligible).Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }

        private void Actor(CharacterConfigSO roster, WorkbenchStage.Actor actor, bool verifyActivation = false)
        {
            string order = Resolution(roster, actor.Name, out var selected);
            Require(ReferenceEquals(selected, actor.Config) && actor.Root, "角色配置或预制体已变化 · " + actor.Name);
            Add("actor", actor.Name, selected.name, selected.alias, selected.characterType, order);
            var prefab = Resources.Load<GameObject>($"Character Art/{actor.Name}/Character - [{actor.Name}]");
            Require(prefab && prefab.GetComponent<RectTransform>() == actor.Root, "预制体解析不一致 · " + actor.Name);
            Asset(prefab);
            var animator = verifyActivation ? AfterCreation<Animator>(actor.Root, actor.Root) : prefab.GetComponentInChildren<Animator>();
            var layers = animator ? animator.transform.Find("Renderers") : null;
            Require(layers && layers.childCount == actor.Layers.Count && layers.childCount > 0, "角色图层数量不符 · " + actor.Name);
            for (int i = 0; i < actor.Layers.Count; ++i)
            {
                var actual = verifyActivation ? AfterCreation<Image>(actor.Root, layers.GetChild(i)) :
                    layers.GetChild(i).GetComponentInChildren<Image>();
                Require(actual && actual == actor.Layers[i].Image, $"无法确认图层 · {actor.Name} / {i}");
                Add("layer", actor.Name, i);
                Asset(actual);
                if (actual.sprite) Asset(actual.sprite);
            }
        }

        private WorkbenchRouteEvidence() { }

        private void Record(COMMANDS.CommandProjection call)
        {
            var definition = call.Definition;
            Add(call.Line, call.Ordinal, call.Column, call.Name, call.Receiver?.Text, call.Issues, call.Wait,
                definition.Scope, definition.Name, definition.Handler, definition.Targets, definition.OnStop, definition.Coroutine);
            foreach (var value in call.Values)
                Add(value.Field.Name, value.Field.ValueType.FullName, value.Field.Kind, value.Field.DefaultValue,
                    value.Field.Unit, value.Field.Range, value.Supplied, value.Value);
        }

        // A changed field in the shared command contract must remain distinguishable
        // from a new asset import. Both comparisons use the actual receipt encoding.
        internal static string ProjectedCalls(IEnumerable<COMMANDS.CommandProjection> calls)
        {
            var trace = new WorkbenchRouteEvidence();
            foreach (var call in calls) trace.Record(call);
            return trace.Proof;
        }

        // Reuse the route's effective configuration, imported dependencies and
        // exact prefab layers. This digest is never a Game View receipt.
        internal static string SpriteBinding(WorkbenchStage.Actor actor, IEnumerable<Sprite> targets)
        {
            var proof = new WorkbenchRouteEvidence();
            var setup = AssetDatabase.LoadAssetAtPath<DialogueSystemConfigurationSO>(
                "Assets/_Main/Configuration/Dialogue System Configuration.asset");
            Require(setup && setup.characterConfigurationAsset && setup.characterConfigurationAsset.characters != null,
                "角色配置不可用。");
            var roster = setup.characterConfigurationAsset;
            WorkbenchSpriteReview.Unique(roster.characters, actor.Name);
            proof.Asset(setup);
            proof.Asset(roster);
            proof.Actor(roster, actor, verifyActivation: true);
            foreach (var target in targets) proof.Asset(target);
            return WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(proof.Proof + proof.ContentProof()));
        }

        internal WorkbenchRouteEvidence(WorkbenchScript script, bool includeArrivalExit = false)
            : this(script, includeArrivalExit, WorkbenchGameRoute.Key, WorkbenchGameRoute.Locale, WorkbenchGameRoute.Version) { }

#if GOLDFISH_DIRECTOR_ENGLISH
        internal static WorkbenchRouteEvidence EnglishOpening(WorkbenchScript script) =>
            new(script, false, WorkbenchYuriExcerpt.English, "en", WorkbenchYuriExcerpt.Carrier);
#endif

        private WorkbenchRouteEvidence(WorkbenchScript script, bool includeArrivalExit, string key, string locale, string version)
        {
            // Never certify managed references cached before an import or a Play domain reload.
            script = new WorkbenchScript(script.Draft, new WorkbenchCatalog());
            const string config = "Assets/_Main/Configuration/";
            int through = includeArrivalExit ? 94 : 91;
            Require(script.Draft.CanEdit && script.Beats.Count >= through &&
                WorkbenchCatalog.Key(script.Draft.SourcePath) == key &&
                WorkbenchCatalog.Locale(script.Draft.SourcePath) == locale && script.Version == version, "入口版本、语言或编码未核验。");
            Add(Application.unityVersion, script.Draft.EncodingLabel, script.Version, WorkbenchGameRoute.Manifest);
            var setup = AssetDatabase.LoadAssetAtPath<DialogueSystemConfigurationSO>(config + "Dialogue System Configuration.asset");
            Asset(setup);
            Asset(setup.characterConfigurationAsset);
            Asset(AssetDatabase.LoadAssetAtPath<VisualNovelSO>(config + "Visual Novel Configuration.asset"));
            Asset(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Main Menu.unity"));
            Asset(AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/Scenes/Game Scene.unity"));
            Asset(AssetDatabase.LoadMainAssetAtPath("Assets/_Main/Input/VisualNovel Input.inputactions"));
            var stage = new WorkbenchStage(script, 90);
            Require(!stage.SkippedBranches && stage.Actors.Count == 2, "开场角色或分支与核验结果不一致。");
            foreach (var actor in stage.Actors) Actor(setup.characterConfigurationAsset, actor);
            foreach (var beat in script.Beats.Take(through))
            {
                Require(beat.Row.sourceLine == beat.Index + 1 && beat.Arms.Count == 0, "入场路线行来源已变化。");
                foreach (var cue in beat.Cues)
                {
                    var call = cue.Call;
                    var definition = call.Definition;
                    Require(cue.Supported && definition != null, $"第 {beat.Index + 1} 行的指令语义未核验。");
                    Record(call);
                    if (cue.Operation == "setsprite")
                    {
                        var actor = stage.Actors.SingleOrDefault(a => a.Name == cue.Receiver);
                        if (actor == null || cue.Layer < 0 || cue.Layer >= actor.Layers.Count ||
                            !actor.Config.sprites.TryGetValue(cue.Key, out var sprite) || !sprite)
                            throw new InvalidDataException($"第 {beat.Index + 1} 行立绘或图层无法确认 · {cue.Key}");
                        Add(cue.Layer, cue.Key);
                        Asset(sprite);
                    }
                    if (cue.Audio || cue.Operation == "setlayermedia")
                    {
                        var media = cue.Asset;
                        Require(media && Resources.Load(WorkbenchCatalog.Key(cue.AssetPath), media.GetType()) == media,
                            $"第 {beat.Index + 1} 行的资源解析不一致 · {cue.Key}");
                        Asset(media);
                    }
                    if (cue.Mask) Asset(cue.Mask);
                }
            }
        }
    }
}
