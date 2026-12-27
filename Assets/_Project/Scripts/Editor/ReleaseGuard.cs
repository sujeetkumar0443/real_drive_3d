using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using RealDrive.Core;
using RealDrive.Levels;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_44: assets that must not ship (see Documentation/ReleaseBrandAudit.md). The check looks at what really goes into a build: the enabled build scenes, everything under a Resources folder
    /// and the car list. Menu: Real Drive > Release Check. A build with the scripting define RD_RELEASE FAILS while a blocker is still referenced; without it the build only warns.
    /// </summary>
    public sealed class ReleaseGuard : IPreprocessBuildWithReport
    {
        public const string Define = "RD_RELEASE";
        const string CarArt = "Assets/_Project/Art/TrafficCars";

        /// <summary>One thing the owner has to replace: it is "in" the game when a referenced path starts with any of the prefixes.</summary>
        public sealed class Blocker
        {
            public readonly string name, reason;
            public readonly string[] prefixes;
            public Blocker(string name, string reason, params string[] prefixes) { this.name = name; this.reason = reason; this.prefixes = prefixes; }
        }

        /// <summary>Pure list logic (unit tested): the blockers that at least one referenced path belongs to.</summary>
        public static List<Blocker> Referenced(IEnumerable<string> referencedPaths, IEnumerable<Blocker> blockers)
        {
            var paths = referencedPaths.Select(p => p.Replace('\\', '/')).ToList();
            return blockers.Where(b => b.prefixes.Any(x => paths.Any(p => p.StartsWith(x, StringComparison.OrdinalIgnoreCase)))).ToList();
        }

        /// <summary>The blockers of this project: every Sketchfab car model, every female character and the crowd atlas that contains them.</summary>
        public static List<Blocker> ProjectBlockers()
        {
            var list = new List<Blocker>();
            if (Directory.Exists(CarArt))
                foreach (var dir in Directory.GetDirectories(CarArt).Select(Path.GetFileName).OrderBy(s => s))
                    list.Add(new Blocker("car " + dir, "Sketchfab model: licence not verified, body shape copies a real car",
                        $"{CarArt}/{dir}/", $"Assets/_Project/Prefabs/PlayerCars/{dir}.", $"Assets/_Project/Prefabs/Traffic/{dir}."));
            for (int i = 1; i <= 10; i++)
            {
                string n = i.ToString("00");
                list.Add(new Blocker("female character F" + n, "TEST ONLY in CrashDrive: author and licence unknown",
                    $"Assets/_Project/Art/Characters/Female/Char_F{n}_", $"Assets/_Project/Art/Characters/Portraits/Portrait_F{n}.", $"Assets/_Project/Resources/Passengers/Pax_F{n}.", $"Assets/_Project/Prefabs/Characters/Driver_F{n}."));
            }
            list.Add(new Blocker("crowd atlas", "contains the textures of the TEST ONLY female characters", "Assets/_Project/Art/Characters/Crowd/"));
            // PROMPT_55 listed twelve pictures of the city pack with readable real names. PROMPT_59 painted them over (see ReleaseBrandAudit.md), so they are not blockers any more.
            return list;
        }

        /// <summary>Every asset that ships: the enabled build scenes, all Resources assets and the car list, with their dependencies.</summary>
        public static string[] ShippingPaths()
        {
            var roots = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
            roots.AddRange(AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/") && p.Contains("/Resources/") && !AssetDatabase.IsValidFolder(p)));
            var cars = AssetDatabase.FindAssets("t:CarCatalog").Select(AssetDatabase.GUIDToAssetPath);
            roots.AddRange(cars);
            return AssetDatabase.GetDependencies(roots.Distinct().ToArray(), true);
        }

        public static List<Blocker> Check() { var list = Referenced(ShippingPaths(), ProjectBlockers()); list.AddRange(AdBlockers(AssetDatabase.LoadAssetAtPath<AdsConfig>(AdsBuild.ConfigPath))); return list; }

        /// <summary>PROMPT_65: empty ad IDs, the sample App ID and test ads must not ship (unit tested).</summary>
        public static List<Blocker> AdBlockers(AdsConfig config) => config == null ? new List<Blocker> { new Blocker("ads", "AdsConfig.asset is missing") }
            : config.ReleaseProblems().Select(p => new Blocker("ads", p + " (see Documentation/BuildGuide.md, Fill in the ad IDs)")).ToList();

        public static string Message(List<Blocker> found)
        {
            if (found.Count == 0) return "[Release Check] No blockers: nothing from the block list is referenced by a shipping scene, Resources or the car list, and the ad IDs are complete.";
            var sb = new StringBuilder($"[Release Check] {found.Count} BLOCKER(S) still referenced by a shipping scene, Resources or the car list, or missing for the ads (see Documentation/ReleaseBrandAudit.md):\n");
            foreach (var b in found) sb.Append("  - ").Append(b.name).Append(": ").Append(b.reason).Append('\n');
            return sb.ToString();
        }

        [MenuItem("Real Drive/Release Check")]
        public static void MenuCheck()
        {
            var found = Check();
            if (found.Count == 0) Debug.Log(Message(found)); else Debug.LogWarning(Message(found));
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/release_check.txt", Message(found));
        }

        public static bool IsReleaseDefine(string defines) => !string.IsNullOrEmpty(defines) && defines.Split(';').Any(d => d.Trim() == Define);

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            var found = Check();
            if (found.Count == 0) return;
            var target = NamedBuildTarget.FromBuildTargetGroup(report.summary.platformGroup);
            if (IsReleaseDefine(PlayerSettings.GetScriptingDefineSymbols(target))) throw new BuildFailedException(Message(found));
            Debug.LogWarning(Message(found));
        }
    }
}
