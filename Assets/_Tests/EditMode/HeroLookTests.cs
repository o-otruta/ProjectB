using System.Collections.Generic;
using NUnit.Framework;
using ProjectB.Elements;
using ProjectB.Player;
using UnityEngine;

namespace ProjectB.Tests.EditMode
{
    /// <summary>
    /// Plan 22.4d: <see cref="HeroLook"/> — one property block for the hero's hit flash, status tint and ice. The tint
    /// survives a flash, a Frozen hero is ice, death and revive clear everything, and with nothing shown the block is
    /// removed (the hero goes back to the SRP Batcher).
    /// </summary>
    public class HeroLookTests
    {
        private static readonly int HitFlashId = Shader.PropertyToID("_HitFlash");
        private static readonly int StatusTintId = Shader.PropertyToID("_StatusTint");
        private static readonly int StatusIceId = Shader.PropertyToID("_StatusIce");

        private readonly List<Object> created = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = created.Count - 1; i >= 0; i--)
            {
                if (created[i] != null) Object.DestroyImmediate(created[i]);
            }
            created.Clear();
        }

        [Test]
        public void StatusTint_SurvivesAHitFlash()
        {
            var (look, renderers) = NewLook();
            Color fire = ElementConfig.Default.GetStatusTint(StatusFlags.Burning);
            look.SetStatus(StatusFlags.Burning, fire, 0f);
            AssertBlock(renderers[0], 0f, fire, 0f);

            look.SetHitFlash(1f);
            AssertBlock(renderers[0], 1f, fire, 0f);
            AssertBlock(renderers[1], 1f, fire, 0f);

            look.SetHitFlash(0f);
            Assert.IsTrue(renderers[0].HasPropertyBlock(), "the end of the flash keeps the tint");
            AssertBlock(renderers[0], 0f, fire, 0f);
            Assert.AreEqual(StatusFlags.Burning, look.Status);
        }

        [Test]
        public void Frozen_IsIce()
        {
            var (look, renderers) = NewLook();
            Color frost = ElementConfig.Default.GetStatusTint(StatusFlags.Frozen);
            look.SetStatus(StatusFlags.Frozen, frost, 1f);
            AssertBlock(renderers[0], 0f, frost, 1f);

            look.SetStatus(StatusFlags.Chilled, ElementConfig.Default.GetStatusTint(StatusFlags.Chilled), 0f);
            Assert.AreEqual(0f, Read(renderers[0]).GetFloat(StatusIceId), "thawed");
        }

        [Test]
        public void NothingShown_RemovesTheBlock()
        {
            var (look, renderers) = NewLook();
            Assert.IsFalse(renderers[0].HasPropertyBlock(), "no block at rest");
            look.SetHitFlash(0.6f);
            Assert.IsTrue(renderers[0].HasPropertyBlock());
            look.SetHitFlash(0f);
            Assert.IsFalse(renderers[0].HasPropertyBlock(), "back to the SRP Batcher");
            Assert.IsFalse(look.HasBlock);
        }

        [Test]
        public void Clear_OnDeathAndRevive_WipesTintIceAndFlash()
        {
            var (look, renderers) = NewLook();
            look.SetStatus(StatusFlags.Frozen, ElementConfig.Default.GetStatusTint(StatusFlags.Frozen), 1f);
            look.SetHitFlash(1f);
            look.Clear();
            Assert.AreEqual(StatusFlags.None, look.Status);
            Assert.AreEqual(0f, look.HitFlash);
            Assert.AreEqual(0f, look.StatusIce);
            Assert.IsFalse(renderers[0].HasPropertyBlock());
        }

        [Test]
        public void HeroHealth_DieAndRevive_ClearTheLook()
        {
            var go = Track(new GameObject("Hero"));
            var visuals = new GameObject("Visuals");
            visuals.transform.SetParent(go.transform, false);
            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.transform.SetParent(visuals.transform, false);
            var hero = go.AddComponent<HeroHealth>();
            hero.RefreshRenderers();
            var renderer = body.GetComponent<MeshRenderer>();

            hero.Look.SetStatus(StatusFlags.Burning, ElementConfig.Default.GetStatusTint(StatusFlags.Burning), 0f);
            Assert.IsTrue(renderer.HasPropertyBlock(), "the hero's own renderer carries the tint");

            hero.DebugKill();
            Assert.AreEqual(StatusFlags.None, hero.Look.Status, "death clears the tint");
            Assert.IsFalse(renderer.HasPropertyBlock());

            hero.Look.SetStatus(StatusFlags.Poisoned, ElementConfig.Default.GetStatusTint(StatusFlags.Poisoned), 0f);
            hero.Revive(1f);
            Assert.AreEqual(StatusFlags.None, hero.Look.Status, "revive starts clean");
            Assert.IsFalse(renderer.HasPropertyBlock());
        }

        [Test]
        public void Flash_AndTint_AllocateNothing()
        {
            var (look, _) = NewLook();
            Color fire = ElementConfig.Default.GetStatusTint(StatusFlags.Burning);
            Color poison = ElementConfig.Default.GetStatusTint(StatusFlags.Poisoned);
            void Frame(int i)
            {
                look.SetHitFlash((i % 10) / 10f);
                look.SetStatus(i % 40 < 20 ? StatusFlags.Burning : StatusFlags.Poisoned, i % 40 < 20 ? fire : poison, 0f);
                if (i % 100 == 99) look.Clear();
            }

            for (int i = 0; i < 100; i++) Frame(i);
            Assert.IsTrue(GcAllocs.CanCount());
            GcAllocs.Begin();
            for (int i = 100; i < 600; i++) Frame(i);
            int allocations = GcAllocs.End();
            Assert.AreEqual(0, allocations, "no allocations in the frame");
        }

        private (HeroLook look, Renderer[] renderers) NewLook()
        {
            var renderers = new Renderer[2];
            for (int i = 0; i < renderers.Length; i++)
            {
                var go = Track(GameObject.CreatePrimitive(PrimitiveType.Cube));
                renderers[i] = go.GetComponent<MeshRenderer>();
            }
            var look = new HeroLook();
            look.Bind(renderers);
            return (look, renderers);
        }

        private static MaterialPropertyBlock Read(Renderer r)
        {
            var block = new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            return block;
        }

        private static void AssertBlock(Renderer r, float flash, Color tint, float ice)
        {
            Assert.IsTrue(r.HasPropertyBlock());
            MaterialPropertyBlock block = Read(r);
            Assert.AreEqual(flash, block.GetFloat(HitFlashId), 1e-4f, "_HitFlash");
            Color t = block.GetColor(StatusTintId);
            Assert.AreEqual(tint.r, t.r, 1e-4f, "_StatusTint.r");
            Assert.AreEqual(tint.g, t.g, 1e-4f, "_StatusTint.g");
            Assert.AreEqual(tint.b, t.b, 1e-4f, "_StatusTint.b");
            Assert.AreEqual(tint.a, t.a, 1e-4f, "_StatusTint.a");
            Assert.AreEqual(ice, block.GetFloat(StatusIceId), 1e-4f, "_StatusIce");
        }

        private T Track<T>(T obj) where T : Object
        {
            created.Add(obj);
            return obj;
        }
    }
}
