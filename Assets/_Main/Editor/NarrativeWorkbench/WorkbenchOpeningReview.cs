using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Goldfish.Narrative.Editor
{
    // Diagnostic index from the recorded C58A8139 trace. None of these hashes
    // can authorize a new route. Acceptance still uses the complete raw trace.
    internal static class WorkbenchOpeningReview
    {
        private static readonly Dictionary<string, string> Imports = new(StringComparer.Ordinal)
        {
            ["Assets/_Main/Configuration/Dialogue System Configuration.asset"] = "1056ad92c0a3908a7993056df412d910",
            ["Assets/_Main/Configuration/Character Configuration Asset.asset"] = "c15d34c4d8b30e01132f5f441d8345f8",
            ["Assets/_Main/Configuration/Visual Novel Configuration.asset"] = "f8559e78b4464d13c55538da9f4663c5",
            ["Assets/Scenes/Main Menu.unity"] = "eb2ce0b9887d09ea34e1f0ad3e7ab251",
            ["Assets/Scenes/Game Scene.unity"] = "5609d41cca2fd96c7d22fc10a80ff2e2",
            ["Assets/_Main/Input/VisualNovel Input.inputactions"] = "9307445bfe018dd35c73958cba11c374",
            ["Assets/_Main/Resources/Character Art/Yuri/Character - [Yuri].prefab"] = "0a4f27f3d9ff606a33579bb3b46a94ce",
            ["Assets/_Main/Resources/Character Art/Yuri/Images/yuri_body_01.png"] = "e31e1a02b46850b5dc9d7c407c1ca663",
            ["Assets/_Main/Resources/Character Art/Yuri/Images/yuri_face_00.png"] = "ac898bf2c342e1710e6a7daed06272bf",
            ["Assets/_Main/Resources/Character Art/Asako/Character - [Asako].prefab"] = "6013d250f1b46777a195a2496602be32",
            ["Assets/_Main/Resources/Character Art/Asako/Images/asako_body.png"] = "8b24bcf86e7e7e6db1cdb0ad05599f47",
            ["Assets/_Main/Resources/Character Art/Asako/Images/empty.png"] = "5140cc237d2c6b133682643642cfa0e2",
            ["Assets/_Main/Resources/Character Art/Asako/Images/asako_face_01.png"] = "0c8f77f915aa8a6aaf63d06ff58ea976",
            ["Assets/_Main/Resources/Graphics/BG Images/Shot19.png"] = "c33ef74cf0716699959c027271cf859b",
            ["Assets/_Main/Resources/Graphics/BG Images/Shot20.png"] = "d83145e8dc5b34fd89d52216fbf4de95",
            ["Assets/_Main/Resources/Graphics/BG Images/Shot00.png"] = "a9aa32b9c0eda50c48b02d679e995c0b",
            ["Assets/_Main/Resources/Graphics/BG Images/Background05.png"] = "9787d0a42ccf5d974cb92b30e24b9520",
            ["Assets/_Main/Resources/Audio/Music/Asako_and_Yuri_maou_bgm_healing15.mp3"] = "ce8f3f09f5f96df5b123aa992831eec8",
            ["Assets/_Main/Resources/Character Art/Yuri/Images/yuri_body_00.png"] = "fcb0d43bb129ff48aac2af4e5342cd4e",
            ["Assets/_Main/Resources/Character Art/Yuri/Images/yuri_face_02.png"] = "7513e35dc83786f649c244a7e19e8952",
        };
        private const string Content = "662EED7003090FC71743D7668C94EDA027BFCA5F6A7C00BB807343E4F55EEBB6";
        private const string Bindings = "4C209F5CB0BD421C2DF743AA8A7EA7B5CB5CD04D387F0C09FE813B17059A2E08";
        // Two independent imports on the 959db07 pair. The four texture rows
        // include the unchanged Shot00 control. See Tests/DirectorOpening.md.
        internal const string PairedTrace = "550AD86925DAF5ECDC1385D16352BB608FFE1A45FC66CBDE942C5159F2CD4200";
        private const string PairedGame = "9D14F0EE0B84A84BE278092EDAF5252D480DCE0AFAF44FD0B38DBC9F2B04960C";
        // Exact 4f5d0d9 pair. The only Character_Sprite delta from the
        // ownership fix links the reveal tween to the instance lifetime.
        private const string ChapterGame = "B324A14FEACB2B4D1A04FC7BAED71A4D41C4683900A84BD9490019000804D5E1";
        private const string ChapterSprite = "9E0A8B1ECA7061C68D5178F97FF6C9E34D1533FD13C7189817C2BDC4F0E09F4E";
        private const string PairedTextures = "A3D0B1BD4FE3643E8FD40CDB25544DA94D4912218DB6C966644CAFEA265CB4E5";
        private static string lastLog;

        // A historical receipt proves arrival, but the 96f18de receiver rewrote
        // this material on shutdown. A matching route must never waive ownership.
        internal const string FaceAsset = "Assets/_Main/Shaders/2Dshader/Custom_DarkenFaceShader.mat";
        internal const string FaceController = "Assets/_Main/Scripts/Core/Characters/CharacterEffects/DarkenFaceController.cs";
        internal const string FaceSprite = "Assets/_Main/Scripts/Core/Characters/Charactertypes/Character_Sprite.cs";

        internal static string FaceProblem(Func<string, string> digest, bool chapter = false)
        {
            if (digest(FaceController) != "4558D10EF7FEC8B86A98C9FA281D71EC25A241089CC0C16BBAA26BC23C717296" ||
                digest(FaceSprite) != (chapter ? ChapterSprite : "2683DCB7C77AEF06CF56874780D0EE2775C99FDA2DFB18857545BB2F18E3ED5E"))
                return "未核实角色图层使用独立材质，已停止游戏试演。请核对角色运行时版本。";
            if (digest(FaceAsset) != "CEDD83FE943A6AD029E6A09E0DF55CF39A1F8FDD4255ED22EB71A0DEF4CFD3B1" ||
                digest(FaceAsset + ".meta") != "13EF7CDBA0A8B219331832C806D9AE906623BC1BC23FAD430945E41F78D6DB3E")
                return "角色面部材质或资源标识已变化，请核对原始文件。";
            return null;
        }

        // A legacy route trace contains no compiled game approval. Keep it
        // available to detached edition inspection, never to a playback request.
        internal static string PlaybackInputs(string component, Func<string, string> digest) =>
            FaceProblem(digest) ?? (component == WorkbenchExchange.SceneComponent ? null :
                "旧版或缺失的场景对白组件只能用于只读比对。游戏试演需核对运行时、导入资源和场景组件。");

        internal static string CheckPlayback(WorkbenchRouteEvidence trace)
        {
            string component = AssetDatabase.GUIDToAssetPath(WorkbenchExchange.SceneComponentGuid);
            string Read(string path) => File.Exists(path) ? WorkbenchExchange.Hash(File.ReadAllBytes(path)) : "";
            bool chapter = Read(FaceSprite) == ChapterSprite;
            string issue = chapter && component == WorkbenchExchange.SceneComponent
                ? FaceProblem(Read, true) : PlaybackInputs(component, Read);
            if (issue != null) return issue;
            var face = AssetDatabase.LoadAssetAtPath<Material>(FaceAsset);
            if (!face || EditorUtility.IsDirty(face) || AssetDatabase.AssetPathToGUID(FaceAsset) !=
                "ae89d9e26a278fa40be36d38a6fec1c8") return "面部材质缺失、尚未保存或导入状态异常，已停止游戏试演。";
            return Check(trace, component, chapter);
        }

        internal static string Backgrounds(IEnumerable<string> paths)
        {
            var proof = new StringBuilder();
            foreach (string path in paths.Where(p => p.Contains("/BG Images/")).OrderBy(p => p, StringComparer.Ordinal))
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!texture || !importer || EditorUtility.IsDirty(texture) || EditorUtility.IsDirty(importer))
                    throw new InvalidDataException("背景图或导入设置缺失或尚未保存 · " + path);
                importer.GetSourceTextureWidthAndHeight(out int width, out int height);
                var deps = AssetDatabase.GetDependencies(path, true);
                proof.Append(path).Append('|').Append(AssetDatabase.AssetPathToGUID(path)).Append('|')
                    .Append(width).Append('x').Append(height).Append('|')
                    .Append(texture.width).Append('x').Append(texture.height).Append('|')
                    .Append(texture.mipmapCount).Append('|').Append(texture.format).Append('|')
                    .Append(texture.graphicsFormat).Append('|').Append(importer.GetAutomaticFormat("Standalone")).Append('|')
                    .Append(texture.imageContentsHash).Append('|').Append(string.Join(",", deps)).Append('\n');
            }
            return proof.ToString();
        }

        // This is an allowlist of complete reviewed editions, never a per-file
        // fallback. The original and paired import hashes cannot be interleaved.
        internal static string PairedProblem(string version, string game, string bindings, string raw, string textures, bool chapter = false)
        {
            if (version != PairedTrace) return "开场演出依赖不属于已核验的整版。";
            if (game != (chapter ? ChapterGame : PairedGame)) return "运行时代码、平台或依赖包已变化。";
            if (bindings != Bindings) return "演员、资源身份或指令绑定已变化。";
            if (raw != Content) return "演出资源或导入设置文件已变化。";
            if (textures != PairedTextures) return "背景图导入尺寸、格式、内容或关联依赖已变化。";
            return null;
        }

        internal static string Check(WorkbenchRouteEvidence trace) =>
            Check(trace, AssetDatabase.GUIDToAssetPath(WorkbenchExchange.SceneComponentGuid));

        private static string Check(WorkbenchRouteEvidence trace, string component, bool chapter = false)
        {
            string version = trace.Version;
            if (version == WorkbenchGameRoute.ReviewedDependencies && component == WorkbenchExchange.LegacySceneComponent)
                return null;
            if (version == PairedTrace && component == WorkbenchExchange.SceneComponent)
            {
                string game = WorkbenchExchange.GameRevision();
                string raw = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(trace.ContentProof()));
                string textures = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(Backgrounds(trace.Imports.Keys)));
                string error = PairedProblem(version, game, trace.BindingVersion, raw, textures, chapter);
                if (error == null) return null;
                Warn($"DIRECTOR_PAIR_BLOCKED trace={version} game={game} bindings={trace.BindingVersion} content={raw} textures={textures}");
                return error + " 请重新核对试演版本，详情见控制台。";
            }
            if (version == PairedTrace || version == WorkbenchGameRoute.ReviewedDependencies)
                return "场景对白组件与开场资源不属于同一核验版，请核对工程。";
            var report = Compare(version, trace.Imports, trace.BindingVersion, trace.ContentProof());
            Warn(report.detail);
            return report.reason;
        }

        private static void Warn(string detail)
        {
            if (lastLog == detail) return;
            lastLog = detail;
            Debug.LogWarning(detail);
        }

        // These comparisons explain a refusal only. Never substitute a previous
        // import hash, compare a prefix for approval or silently recertify a pair.
        internal static (string reason, string detail) Compare(string version, IReadOnlyDictionary<string, string> actual,
            string bindings, string bytes)
        {
            var changed = Imports.Keys.Union(actual.Keys, StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal)
                .Where(p => !Imports.TryGetValue(p, out string expected) || !actual.TryGetValue(p, out string value) ||
                    expected != value).ToArray();
            string raw = WorkbenchExchange.Hash(Encoding.UTF8.GetBytes(bytes));
            var log = new StringBuilder("DIRECTOR_OPENING_BLOCKED expected=").Append(WorkbenchGameRoute.ReviewedDependencies)
                .Append(" actual=").Append(version).Append(" bindings=").Append(bindings)
                .Append(" bindingsMatch=").Append(bindings == Bindings).Append(" content=").Append(raw)
                .Append(" contentMatch=").Append(raw == Content).Append(" importsChanged=").Append(changed.Length);
            foreach (var path in changed)
            {
                Imports.TryGetValue(path, out string expected);
                actual.TryGetValue(path, out string observed);
                log.Append("\nDIRECTOR_IMPORT ").Append(path).Append(" expected=").Append(expected ?? "absent")
                    .Append(" actual=").Append(observed ?? "absent");
            }
            string problem = raw != Content ? "演出资源或元数据文件已改变" :
                bindings != Bindings ? "角色、指令或资源身份已改变" :
                changed.Length == 0 ? "演出依赖顺序或版本已改变" :
                "导入依赖已改变 · " + Path.GetFileName(changed[0]) + (changed.Length > 1 ? $" 等 {changed.Length} 项" : "");
            return ($"{problem}。开场版本 {version.Substring(0, 12)} 未核验，详情见控制台。", log.ToString());
        }
    }
}
