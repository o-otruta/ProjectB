// Unity eval script (MCP `eval` with file=tools/staging/stage_map.cs, Play Mode on): stages a map for screenshots.
// Edit the three values below. Web quality, quality level 3 (baked floor, as on the tablet), fixed seed 424242,
// the hero at (X, 1, Z) — at y = 0 the capsule sinks into the floor collider — and the HUD hidden.
// The first eval after entering Play Mode often answers 400 and Boot can route to another seed: run it again until
// it prints seed=424242. Then run freeze.cs.
string mapId = "poison_swamp";   // DevMapLaunch.PlayableIds(): night_forest, poison_swamp
float heroX = -23f, heroZ = -5f; // the swamp reference spot of the 22.5a remarks
UnityEditor.AssetDatabase.Refresh();
UnityEngine.QualitySettings.SetQualityLevel(2, true);
ProjectB.Arena.ArenaGenerator.SetNextRunSeedOverride(424242);
var map = ProjectB.UI.DevMenu.DevMapLaunch.Find(mapId);
ProjectB.UI.DevMenu.DevMapLaunch.TryPrepare(map);
UnityEngine.SceneManagement.SceneManager.LoadScene("Gameplay");
await System.Threading.Tasks.Task.Delay(6000);
var gq = ProjectB.Visuals.GraphicsQualityService.Current;
gq.SetLevel(3, false);
var hero = UnityEngine.Object.FindAnyObjectByType<ProjectB.Player.HeroMovement>();
var pos = new UnityEngine.Vector3(heroX, 1f, heroZ);
var rb = hero.GetComponent<UnityEngine.Rigidbody>();
if (rb != null) rb.position = pos;
hero.transform.position = pos;
foreach (var c in UnityEngine.Object.FindObjectsByType<UnityEngine.Canvas>()) { if (c.isRootCanvas) c.enabled = false; }
await System.Threading.Tasks.Task.Delay(2500);
var gen = UnityEngine.Object.FindAnyObjectByType<ProjectB.Arena.ArenaGenerator>();
return "seed=" + gen.CurrentSeed + " level=" + gq.Level + " hero=" + hero.transform.position;
