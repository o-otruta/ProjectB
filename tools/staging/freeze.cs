// Unity eval script: after stage_map.cs, or to move the hero to another spot. Lets the camera settle, removes the
// enemies from the frame and stops time, so game_view captures a still frame. Set moveHero to false to stay put.
bool moveHero = false;
float heroX = -8.5f, heroZ = 31.5f;
UnityEngine.Time.timeScale = 1f;
var hero = UnityEngine.Object.FindAnyObjectByType<ProjectB.Player.HeroMovement>();
if (moveHero)
{
    var pos = new UnityEngine.Vector3(heroX, 1f, heroZ);
    var rb = hero.GetComponent<UnityEngine.Rigidbody>();
    if (rb != null) rb.position = pos;
    hero.transform.position = pos;
    await System.Threading.Tasks.Task.Delay(2500);
}
else
{
    await System.Threading.Tasks.Task.Delay(1500);
}
foreach (var e in UnityEngine.Object.FindObjectsByType<ProjectB.Enemies.EnemyBase>())
    if (e.gameObject.activeInHierarchy) e.gameObject.SetActive(false);
await System.Threading.Tasks.Task.Delay(300);
UnityEngine.Time.timeScale = 0f;
return "hero=" + hero.transform.position;
