# 19.8 · Визуальный проход по активным способностям

По решению автора Voxel Tornado возвращён к виду из `abilities_before`. Кадры `abilities_after` для Tornado показывают фиолетовую спираль с контуром, снятую на приёмке.

Сняты две серии по 102 кадра для 17 способностей на Lv 1, 10 и 30. Исходная серия использует игровой код `06b52e3`. В HEAD на старте уже был коммит `0a310ed` с документацией и кадрами приёмки 19.7. Незакоммиченный хендофф автора сохранён. [До](../../Screenshots/Sprint19/abilities_before/report.md) · [После](../../Screenshots/Sprint19/abilities_after/report.md)

Проход `Abilities` использует Knight, профиль Full, seed 1900, W34, Web-качество, дневной свет и цифры Compact. Ландшафт 1920×1080 использует FOV кадрирования 50° (фактически 32,5°), портрет 1080×1920 — 39°. Бенчмарк перезагружает игровой scope между способностями. Он отключает автоатаку героя и экранные уведомления о комбо и Overdrive. Каждый уровень начинается с кольца из 18 скелетов на 8–12 м и трёх ближних целей для коротких атак. Выдача идёт в порядке модификаторов карточки через штатный цикл DEV-меню. На Lv 30 выдаётся Area Tome Lv 5. Для Fireball там же включается Steam Blast и подставляются замедленные цели. Визуальные фазы могут слегка сдвигаться из-за времени тика и hit-stop, а последовательность модификаторов одинакова.

## Читаемость

Критерии в ячейках идут от 1 до 6. **1** герой и HP-бар, **2** размер вокселей и толщина кромки, **3** палитра стихии, **4** яркость, **5** читаемый рост, **6** различимость снарядов. ✅ означает выполнение всех шести в обеих ориентациях. У ⚠️ и ❌ указаны номера критериев. Л и П обозначают ландшафт и портрет.

Снаряды Goblin Shooter и Bat сверены по общему префабу EnemyProjectile. Их красная палитра отличается от синего Shooter и стального Chakram. Фаербол Demon Lord использует тот же меш, что и Fireball игрока (масштаб ×1,35). После перекраски палитры Fireball он получил отдельные материалы `DemonFireball_Mat` и `DemonFireball_Glow_Mat` с прежней красной палитрой, иначе снаряд босса тоже стал бы янтарным (тест `DemonFireballDoesNotSharePlayerFireballMaterials`). Янтарные Fireball и MiniDragon отличаются палитрой и формой залпа. Изолированные кадры показывают эти способности на скелетах. [EnemyProjectile](../../Assets/_Prefabs/Projectiles/EnemyProjectile.prefab) · [DemonFireballProjectile](../../Assets/_Prefabs/Projectiles/DemonFireballProjectile.prefab)

| Способность | Lv 1 | Lv 10 | Lv 30 | Наблюдение |
|---|---|---|---|---|
| Orbital Sword | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_orbital_small_sword_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_orbital_small_sword_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_orbital_small_sword_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_orbital_small_sword_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_orbital_small_sword_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_orbital_small_sword_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_orbital_small_sword_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_orbital_small_sword_lv10_port.png) | ⚠️5 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_orbital_small_sword_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_orbital_small_sword_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_orbital_small_sword_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_orbital_small_sword_lv30_port.png) | Меш ограничен конфигом. Длина орбиты на Lv 30 выходит за края портретного кадра. |
| Guardian Shield | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_GuardianShield_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_GuardianShield_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_GuardianShield_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_GuardianShield_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_GuardianShield_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_GuardianShield_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_GuardianShield_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_GuardianShield_lv10_port.png) | ⚠️2 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_GuardianShield_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_GuardianShield_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_GuardianShield_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_GuardianShield_lv30_port.png) | Щиты разнесены по орбите, меньше перекрывают друг друга. |
| Shooter | ⚠️5 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Shooter_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Shooter_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Shooter_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Shooter_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Shooter_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Shooter_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Shooter_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Shooter_lv10_port.png) | ❌4 → ⚠️4<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Shooter_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Shooter_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Shooter_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Shooter_lv30_port.png) | Уменьшены болты и эмиссия. При плотном залпе вокруг героя видны отдельные синие стрелы. |
| Fireball | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Fireball_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Fireball_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Fireball_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Fireball_lv01_port.png) | ❌3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Fireball_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Fireball_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Fireball_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Fireball_lv10_port.png) | ❌36 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Fireball_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Fireball_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Fireball_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Fireball_lv30_port.png) | Снаряды янтарные. На Lv 30 виден циановый круг Steam Blast у замедленной цели. |
| Boomerang | ⚠️5 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Boomerang_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Boomerang_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Boomerang_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Boomerang_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Boomerang_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Boomerang_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Boomerang_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Boomerang_lv10_port.png) | ⚠️2 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_Boomerang_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_Boomerang_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_Boomerang_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_Boomerang_lv30_port.png) | Умеренный рост модели и узнаваемый веер на Lv 30. |
| Chain Lightning | ⚠️3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_ChainLightning_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_ChainLightning_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_ChainLightning_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_ChainLightning_lv01_port.png) | ⚠️3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_ChainLightning_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_ChainLightning_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_ChainLightning_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_ChainLightning_lv10_port.png) | ⚠️3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_ChainLightning_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_ChainLightning_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_ChainLightning_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_ChainLightning_lv30_port.png) | Электрик-синяя линия. На высоких уровнях рост читается по цепочке целей. |
| Buzzsaw Chakram | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_BuzzsawChakram_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_BuzzsawChakram_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_BuzzsawChakram_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_BuzzsawChakram_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_BuzzsawChakram_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_BuzzsawChakram_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_BuzzsawChakram_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_BuzzsawChakram_lv10_port.png) | ⚠️4 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_BuzzsawChakram_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_BuzzsawChakram_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_BuzzsawChakram_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_BuzzsawChakram_lv30_port.png) | Приглушены светлые диски, форма читается по зубцам и тёмному центру. |
| Poison Alchemist | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_PoisonAlchemist_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_PoisonAlchemist_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_PoisonAlchemist_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_PoisonAlchemist_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_PoisonAlchemist_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_PoisonAlchemist_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_PoisonAlchemist_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_PoisonAlchemist_lv10_port.png) | ⚠️45 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_PoisonAlchemist_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_PoisonAlchemist_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_PoisonAlchemist_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_PoisonAlchemist_lv30_port.png) | Масштаб колбы ограничен. На Lv 30 лужи перекрываются, герой и HP-бар различимы. |
| Glacial Shatter | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_GlacialShatter_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_GlacialShatter_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_GlacialShatter_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_GlacialShatter_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_GlacialShatter_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_GlacialShatter_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_GlacialShatter_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_GlacialShatter_lv10_port.png) | ⚠️5 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_GlacialShatter_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_GlacialShatter_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_GlacialShatter_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_GlacialShatter_lv30_port.png) | Кромка тонкая. На Lv 30 значительная часть окружности вне кадра. |
| Ice Aura | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_IceAura_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_IceAura_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_IceAura_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_IceAura_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_IceAura_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_IceAura_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_IceAura_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_IceAura_lv10_port.png) | ⚠️5 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_IceAura_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_IceAura_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_IceAura_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_IceAura_lv30_port.png) | Ограничен рост кристаллов. На Lv 30 кромка ауры частично уходит за кадр. |
| Laser Turret | ⚠️1 → ⚠️1<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_LaserTurret_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_LaserTurret_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_LaserTurret_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_LaserTurret_lv01_port.png) | ⚠️1 → ⚠️1<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_LaserTurret_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_LaserTurret_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_LaserTurret_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_LaserTurret_lv10_port.png) | ❌14 → ⚠️15<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_LaserTurret_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_LaserTurret_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_LaserTurret_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_LaserTurret_lv30_port.png) | Уменьшены корпус и яркость луча. Башня при установке у ног героя частично скрыта его силуэтом. |
| MiniDragon | ❌3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_MiniDragon_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_MiniDragon_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_MiniDragon_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_MiniDragon_lv01_port.png) | ❌3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_MiniDragon_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_MiniDragon_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_MiniDragon_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_MiniDragon_lv10_port.png) | ❌134 → ⚠️1<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_MiniDragon_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_MiniDragon_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_MiniDragon_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_MiniDragon_lv30_port.png) | Янтарный окрас, меньше снаряды. В плотном залпе на Lv 30 всё ещё заметно наложение миньонов. |
| Voxel Tornado | ❌34 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_VoxelTornado_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_VoxelTornado_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_VoxelTornado_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_VoxelTornado_lv01_port.png) | ❌1234 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_VoxelTornado_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_VoxelTornado_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_VoxelTornado_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_VoxelTornado_lv10_port.png) | ❌12345 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_VoxelTornado_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_VoxelTornado_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_VoxelTornado_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_VoxelTornado_lv30_port.png) | В игре восстановлена исходная циановая спираль. Кадры «после» показывают вариант на момент приёмки 19.8. |
| Skyfall Spire | ❌3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_SkyfallSpire_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_SkyfallSpire_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_SkyfallSpire_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_SkyfallSpire_lv01_port.png) | ❌3 → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_SkyfallSpire_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_SkyfallSpire_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_SkyfallSpire_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_SkyfallSpire_lv10_port.png) | ❌3 ⚠️5 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_SkyfallSpire_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_SkyfallSpire_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_SkyfallSpire_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_SkyfallSpire_lv30_port.png) | Золотой столп с умеренным ростом. На Lv 30 кромка телеграфа лишь частично попадает в кадр. |
| Shadow Decoy | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_ShadowDecoy_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_ShadowDecoy_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_ShadowDecoy_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_ShadowDecoy_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_ShadowDecoy_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_ShadowDecoy_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_ShadowDecoy_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_ShadowDecoy_lv10_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_ShadowDecoy_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_ShadowDecoy_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_ShadowDecoy_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_ShadowDecoy_lv30_port.png) | Приманки различимы по фиолетовой форме. На Lv 30 их становится четыре. |
| Black Hole | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_BlackHole_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_BlackHole_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_BlackHole_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_BlackHole_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_BlackHole_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_BlackHole_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_BlackHole_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_BlackHole_lv10_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_BlackHole_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_BlackHole_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_BlackHole_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_BlackHole_lv30_port.png) | Вихрь 19.4 сохраняет прозрачный центр. Осколки Cataclysm Vortex используют фиолетовый акцент. |
| Seismic Hammer | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_EarthquakeSlam_lv01_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_EarthquakeSlam_lv01_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_EarthquakeSlam_lv01_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_EarthquakeSlam_lv01_port.png) | ✅ → ✅<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_EarthquakeSlam_lv10_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_EarthquakeSlam_lv10_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_EarthquakeSlam_lv10_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_EarthquakeSlam_lv10_port.png) | ⚠️5 → ⚠️5<br>[до Л](../../Screenshots/Sprint19/abilities_before/ab_EarthquakeSlam_lv30_land.png) [до П](../../Screenshots/Sprint19/abilities_before/ab_EarthquakeSlam_lv30_port.png) · [после Л](../../Screenshots/Sprint19/abilities_after/ab_EarthquakeSlam_lv30_land.png) [после П](../../Screenshots/Sprint19/abilities_after/ab_EarthquakeSlam_lv30_port.png) | Тонкая янтарная волна. На Lv 30 заметная часть кромки выходит за границы кадра. |

## Визуальный рост и попадания

`scale = clamp(1 + (mechanicalScale − 1) × 0,45; 0,5; 1,6)`. Общий `AbilityVisualConfig` внедряется через `GameLifetimeScope`. Значение 1 соответствует базовому видимому размеру, Overdrive 1,15 и 1,25 даёт ×1,0675 и ×1,1125. Меч учитывает и отношение текущей площади к базовой. Для зон GroundFX радиус по-прежнему задаёт размер в метрах.

Tornado использует исходный масштаб спирали по радиусу и Overdrive. Спираль вращается вокруг центра вихря с момента запуска. Дочерние визуалы снарядов, турели и миньонов масштабируются отдельно. Положение дула MiniDragon сохраняет прежние координаты выстрела.

| Способность | Формула до и после | Lv 1 | Lv 10 | Lv 30 |
|---|---|---:|---:|---:|
| Guardian Shield | max(0,3; 0,75 × OverdriveSizeMultiplier) | 0,75 м | 0,8625 м | 0,9375 м |
| Orbital Sword | currentArea × OverdriveSizeMultiplier / 2 | 0,50 м | 0,575 м | 0,625 м |

Общий визуальный множитель раньше входил в обе формулы. Тест дополнительно увеличивает площадь меча до механического значения 7 и проверяет полное увеличение хитбокса при видимом потолке ×1,6. Префабы и `*Data.asset` способностей по механике совпадают с базой. У снарядов, аур и Tornado радиусы попаданий уже задавались отдельными числами. [Конфиг](../../Assets/Resources/AbilityVisualConfig.asset) · [Тесты](../../Assets/_Tests/EditMode/AbilityVisualTests.cs)

## Палитра

Представительный цвет взят из палитры меша, слоя GroundFX или линии. HDR в таблице — максимальная компонента цвета общего материала, до применения палитры, освещения и постобработки. Для GroundFX в таблице показана кромка.

| Способность | Стихия | Hex | HDR |
|---|---|---|---:|
| Orbital Sword | сталь | `#DCEAF8` | 1,85 |
| Guardian Shield | сталь и золото | `#B4F8FF / #F6BD41` | 1,8 |
| Shooter | электрик | `#46F0FF` | 1,48 |
| Fireball | огонь | `#FFD81E` | 1,48 |
| Boomerang | сталь и латунь | `#F4C22C` | 1,8 |
| Chain Lightning | электрик | `#4785FF` | 1,42 |
| Buzzsaw Chakram | сталь | `#D6DEEC` | 1,48 |
| Poison Alchemist | яд | `#6BCE3B / #39FF14` | 1,8 (колба) |
| Glacial Shatter | лёд | `#8CE8FF` | 0, GroundFX |
| Ice Aura | лёд | `#B2F0FF` | 0,98 (кристаллы) |
| Laser Turret | электрик | `#1F7DFF` | 1,8 (луч) |
| MiniDragon | огонь | `#FFBD35` | 1,48 (пламя) |
| Voxel Tornado | циановый вихрь | `#7DF9FF` | 1,8 (спираль) |
| Skyfall Spire | золото | `#FFD63C` | 2,0 (столп) |
| Shadow Decoy | аркана | `#8C50FF` | 2,2 |
| Black Hole | аркана | `#9E6EFF` | 0, GroundFX |
| Seismic Hammer | земля | `#F0AD63` | 0, GroundFX |

## Производительность

Обе серии сняты в Unity Editor, Web-качество, Knight Full на W34, по 4 секунды замера на сцену. Это замеры приёмки 19.8. Значения draw calls и SetPass округлены. [19.7](../../Screenshots/Sprint19/after_19_7/report.md) · [19.8](../../Screenshots/Sprint19/after_19_8/report.md)

| Сцена | Ориентация | p95, мс | Draw calls | SetPass |
|---|---|---:|---:|---:|
| Natural W34 | Ландшафт | 6,12 → 5,51 | 1113 → 1110 | 124 → 124 |
| Horde W34 | Ландшафт | 5,01 → 4,71 | 842 → 842 | 117 → 117 |
| Boss | Ландшафт | 3,89 → 3,99 | 740 → 740 | 114 → 114 |
| Synergies Lv 20 | Ландшафт | 7,09 → 7,44 | 1805 → 1797 | 133 → 132 |
| Barrels | Ландшафт | 6,96 → 7,42 | 1745 → 1746 | 125 → 125 |
| Natural W34 | Портрет | 5,74 → 5,33 | 844 → 844 | 113 → 113 |
| Horde W34 | Портрет | 5,03 → 4,57 | 694 → 694 | 113 → 113 |
| Boss | Портрет | 4,07 → 4,63 | 723 → 725 | 112 → 112 |
| Synergies Lv 20 | Портрет | 7,45 → 7,48 | 1452 → 1453 | 124 → 124 |
| Barrels | Портрет | 6,36 → 6,85 | 1434 → 1435 | 122 → 123 |

Во всех четырёх сравнениях Synergies и Barrels соблюдены допуски p95 (+0,5 мс) и draw calls (+10%).

## Проверки и открытые вопросы

EditMode — **584/584** после восстановления Tornado. Два теста вихря подтвердили исходный масштаб спирали и **0 B GC** за 600 тиков.

`Sprint19PerfStressTests` — **7/7**. Контроль аллокаций в фазах `Update` и `LateUpdate` измерил **0 B GC**.

Релизная компиляция скриптов **WebGL** через `PlayerBuildInterface.CompilePlayerScripts` с `ScriptCompilationOptions.None` прошла успешно. Unity вернула 28 сборок, включая `ProjectB.Runtime.dll`.

- Границы зон Glacial Shatter, Seismic, Ice Aura и Skyfall на больших радиусах частично оказываются за видимой областью. В портрете это также заметно по орбите меча.
- Турель у ног сливается с рыцарем в момент постановки. Для арт-полиша можно усилить отличимость башни с низкой высотой. Разнос позиции установки затронул бы механику.
- Плотный залп MiniDragon на Lv 30 оставляет небольшое наложение миньонов у героя. Положение выстрелов и интервалы сохранены.

## Изменённые файлы

Серии кадров лежат в `Screenshots/Sprint19/abilities_before/`, `abilities_after/` и `after_19_8/`. У каждой серии есть `report.md`, `captures.csv`, `windows.csv` и телеметрия.

- `AUDIT.md`
- `Assets/Resources/AbilityVisualConfig.asset`
- `Assets/_Materials/ChainLightningMat.mat`
- `Assets/_Materials/Voxels/DemonFireball_Mat.mat`, `DemonFireball_Glow_Mat.mat` (новые)
- `Assets/_Prefabs/Projectiles/DemonFireballProjectile.prefab`
- `Assets/_Materials/LaserTurretBeamMat.mat`
- `Assets/_Materials/Voxels/BuzzsawChakram_Glow_Mat.mat`
- `Assets/_Materials/Voxels/DragonWhelp_Glow_Mat.mat`
- `Assets/_Materials/Voxels/DragonWhelp_Mat.mat`
- `Assets/_Materials/Voxels/FireballProjectile_Glow_Mat.mat`
- `Assets/_Materials/Voxels/FireballProjectile_Mat.mat`
- `Assets/_Materials/Voxels/ShooterProjectile_Glow_Mat.mat`
- `Assets/_Materials/Voxels/SkyfallSpire_Glow_Mat.mat`
- `Assets/_Materials/Voxels/SkyfallSpire_Mat.mat`
- `Assets/_Scripts/Abilities/AbilityVisualConfig.cs`
- `Assets/_Scripts/Abilities/AbilityVisualScale.cs`
- `Assets/_Scripts/Abilities/Active/AbilityProjectile.cs`
- `Assets/_Scripts/Abilities/Active/BoomerangAbility.cs`
- `Assets/_Scripts/Abilities/Active/BoomerangProjectile.cs`
- `Assets/_Scripts/Abilities/Active/ChainLightningAbility.cs`
- `Assets/_Scripts/Abilities/Active/ChakramDisc.cs`
- `Assets/_Scripts/Abilities/Active/DragonFlameProjectile.cs`
- `Assets/_Scripts/Abilities/Active/DragonFollower.cs`
- `Assets/_Scripts/Abilities/Active/FireballAbility.cs`
- `Assets/_Scripts/Abilities/Active/GuardianShieldAbility.cs`
- `Assets/_Scripts/Abilities/Active/IceAuraAbility.cs`
- `Assets/_Scripts/Abilities/Active/LaserTurret.cs`
- `Assets/_Scripts/Abilities/Active/LaserTurretAbility.cs`
- `Assets/_Scripts/Abilities/Active/MiniDragonAbility.cs`
- `Assets/_Scripts/Abilities/Active/OrbitalCompanionAbility.cs`
- `Assets/_Scripts/Abilities/Active/PhantomBladeProjectile.cs`
- `Assets/_Scripts/Abilities/Active/PoisonFlaskAbility.cs`
- `Assets/_Scripts/Abilities/Active/PoisonFlaskProjectile.cs`
- `Assets/_Scripts/Abilities/Active/ShadowDecoyAbility.cs`
- `Assets/_Scripts/Abilities/Active/ShadowDecoyEntity.cs`
- `Assets/_Scripts/Abilities/Active/ShooterAbility.cs`
- `Assets/_Scripts/Abilities/Active/VoxelTornadoAbility.cs`
- `Assets/_Scripts/Abilities/ActiveAbility.cs`
- `Assets/_Scripts/Abilities/HeroAbilities.cs`
- `Assets/_Scripts/Core/Benchmark/VisualBenchmarkReport.cs`
- `Assets/_Scripts/Core/Benchmark/VisualBenchmarkRunner.Abilities.cs`
- `Assets/_Scripts/Core/Benchmark/VisualBenchmarkRunner.cs`
- `Assets/_Scripts/Core/Benchmark/VisualBenchmarkSettings.cs`
- `Assets/_Scripts/Core/GameLifetimeScope.cs`
- `Assets/_Scripts/Editor/Debug/VisualBenchmarkWindow.cs`
- `Assets/_Tests/EditMode/AbilityVisualTests.cs`
- `Assets/_Tests/EditMode/Sprint8SynergiesAndDpsTests.cs`
- `Assets/_VoxelModels/DragonWhelp/AbilityPalette.asset`
- `Assets/_VoxelModels/FireballProjectile/AbilityPalette.asset`
- `Assets/_VoxelModels/SkyfallSpire/AbilityPalette.asset`
- `CONTEXT.md`
- `IMPLEMENTATION_PLAN.md`

Предложенные коммиты

- `feat(benchmark): capture isolated abilities at levels 1, 10 and 30`
- `feat(abilities): separate visual growth from hit radii and tune ability palettes`
