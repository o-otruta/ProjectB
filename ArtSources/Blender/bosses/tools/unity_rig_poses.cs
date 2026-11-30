// Sprint 19.6.4. Script-mode file for Unity MCP eval (file=...): renders every boss part rig in its procedural poses
// (rest, walk, windup, strike, cast, rush) as one strip per boss from a three-quarter angle, then reopens the active scene.
// Set bosses / outDir first. Poses come from BossRig + BossRigProfile, ticked by hand (no Play Mode).
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using ProjectB.Enemies;

string[] bosses = { "GolemBoss", "NecromancerBoss", "FrostLichBoss", "DemonLordBoss" };
string outDir = @"D:\UnityProjects\ProjectB\Screenshots\Sprint19\19_6_4_rig";
System.IO.Directory.CreateDirectory(outDir);
string restore = EditorSceneManager.GetActiveScene().path;
const int S = 520;
string[] poses = { "rest", "walk", "windup", "strike", "cast", "rush" };
string result = "";

void Step(BossRig r, float seconds) { for (float t = 0f; t < seconds; t += 1f / 60f) r.Tick(1f / 60f); }

foreach (var bossName in bosses)
{
    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
    var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
    ground.transform.localScale = new Vector3(6, 1, 6);
    var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.color = new Color(0.33f, 0.45f, 0.26f);
    ground.GetComponent<Renderer>().sharedMaterial = gm;
    var boss = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/" + bossName + ".prefab"));
    boss.transform.position = Vector3.zero;
    boss.transform.rotation = Quaternion.Euler(0, 180, 0);
    var rig = boss.GetComponentInChildren<BossRig>();
    var light = Object.FindFirstObjectByType<Light>(); light.transform.rotation = Quaternion.Euler(50, -30, 0); light.shadows = LightShadows.Soft;
    var cam = Camera.main;
    cam.fieldOfView = 38f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.2f, 0.22f, 0.25f);
    Vector3 focus = new Vector3(0, 3.2f, 0);
    cam.transform.position = focus + new Vector3(-11f, 3.5f, -10f); cam.transform.LookAt(focus);
    var rt = new RenderTexture(S, S, 24); cam.targetTexture = rt;
    var strip = new Texture2D(S * poses.Length, S, TextureFormat.RGB24, false);
    for (int i = 0; i < poses.Length; i++)
    {
        rig.ResetPose();
        Step(rig, 1.1f);
        switch (poses[i])
        {
            case "walk": rig.SetLocomotion(1f); Step(rig, 1.0f); break;
            case "windup": rig.SetWindup(true); Step(rig, 0.9f); break;
            case "strike": rig.SetWindup(true); Step(rig, 0.9f); rig.PlayStrike(); Step(rig, 1f / 30f); break;
            case "cast": rig.PlayCast(); Step(rig, 0.3f); break;
            case "rush": rig.SetRush(true); Step(rig, 0.6f); break;
        }
        cam.Render();
        RenderTexture.active = rt;
        strip.ReadPixels(new Rect(0, 0, S, S), i * S, 0);
    }
    strip.Apply();
    RenderTexture.active = null; cam.targetTexture = null;
    rig.ResetPose();
    System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, "poses_" + bossName + ".png"), strip.EncodeToPNG());
    result += bossName + " ";
}
EditorSceneManager.OpenScene(restore, OpenSceneMode.Single);
return result + "restored " + restore;
