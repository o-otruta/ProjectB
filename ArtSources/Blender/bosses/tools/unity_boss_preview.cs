// Sprint 19.6. Script-mode file for Unity MCP eval (file=...): renders boss prefabs next to the Knight from the gameplay
// camera angle and from the front in a temporary scene, then reopens the active scene. Set bosses / tag / outDir first.
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

string[] bosses = { "NecromancerBoss", "FrostLichBoss" };
string tag = "unity_v2";
string outDir = @"D:\UnityProjects\ProjectB\Screenshots\Sprint19\19_6_2_necro_lich";
System.IO.Directory.CreateDirectory(outDir);
string restore = EditorSceneManager.GetActiveScene().path;
string result = "";
foreach (var bossName in bosses)
{
    var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
    var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
    ground.transform.localScale = new Vector3(6, 1, 6);
    var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.color = new Color(0.33f, 0.45f, 0.26f);
    ground.GetComponent<Renderer>().sharedMaterial = gm;
    var boss = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Enemies/" + bossName + ".prefab"));
    boss.transform.position = new Vector3(0, 0, 2.5f);
    boss.transform.rotation = Quaternion.Euler(0, 180, 0);
    var hero = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Prefabs/Heroes/KnightVisual.prefab"));
    hero.transform.position = new Vector3(2.2f, 0, -1.5f);
    var light = Object.FindFirstObjectByType<Light>(); light.transform.rotation = Quaternion.Euler(50, -30, 0); light.shadows = LightShadows.Soft;
    var cam = Camera.main;
    cam.fieldOfView = 36f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.2f, 0.22f, 0.25f);
    var rt = new RenderTexture(1080, 1080, 24); cam.targetTexture = rt;
    foreach (var (name, offset) in new[] { ("game", new Vector3(0, 22, -13.2f)), ("front", new Vector3(0, 3, -16)) })
    {
        Vector3 focus = new Vector3(0.6f, name == "game" ? 0.6f : 3.6f, 0.8f);
        cam.transform.position = focus + offset; cam.transform.LookAt(focus);
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(1080, 1080, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, 1080, 1080), 0, 0); tex.Apply();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(outDir, tag + "_" + bossName + "_" + name + ".png"), tex.EncodeToPNG());
        result += bossName + "/" + name + " ";
    }
    RenderTexture.active = null; cam.targetTexture = null;
}
EditorSceneManager.OpenScene(restore, OpenSceneMode.Single);
return result + " restored " + restore;
