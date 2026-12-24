using System;
using System.Collections.Generic;
using LittlePlanet.RuntimeInput;
using UnityEngine;

namespace LittlePlanet.PlanetSystem
{
    internal sealed partial class PlanetIce : IDisposable
    {
        private readonly Planet planet;
        private readonly IceGeometry geometry;
        private readonly List<Vector3> surface;
        private readonly List<int> triangles;
        private readonly float thickness;
        private readonly MeshCollider picker;
        private readonly PlanetGrowth plants;
        private GrowthMap.Layer layer;
        private SurfaceTool tool;
        private IceShell shell;
        private bool continuous;
        private readonly float seconds;
        private readonly int sciencePerFragment;
        private readonly float latitudeLimit;
        private readonly IcePatch[] patches;
        private readonly Stack<IcePatch> recycled = new();
        private readonly bool[] cleared;
        private readonly int equatorTiles;
        private float meltedTiles;
        private bool heating;

        public PlanetIce(Planet planet, List<Vector3> surface, List<int> triangles, float latitude, float thickness,
            float fragmentSeconds, int sciencePerFragment, PlanetGrowth plants)
        {
            this.plants = plants;
            this.planet = planet;
            this.surface = surface;
            this.triangles = triangles;
            this.thickness = thickness;
            picker = planet.GetComponent<MeshCollider>();
            this.sciencePerFragment = sciencePerFragment;
            seconds = Mathf.Max(0.05f, fragmentSeconds);
            latitudeLimit = Mathf.Sin(latitude * Mathf.Deg2Rad);
            if (planet.OnSurface)
            {
                Volume = new IceVolume(planet, surface, thickness, latitudeLimit);
                return;
            }
            foreach (var tile in planet.Tiles)
                if (Mathf.Abs(tile.Center.normalized.y) <= latitudeLimit) equatorTiles++;
            patches = new IcePatch[planet.Tiles.Count];
            cleared = new bool[planet.Tiles.Count];
            geometry = new IceGeometry(planet, surface, thickness, latitudeLimit);
            SwitchMode(planet.ContinuousIce);
        }

        private void SwitchMode(bool enabled)
        {
            continuous = enabled;
            layer = plants.Select(enabled);
            if (enabled && shell == null)
                shell = new IceShell(planet, surface, triangles, thickness, latitudeLimit, plants.Map, layer);
            geometry.SetVisible(!enabled);
            shell?.SetVisible(enabled);
            planet.SetEquatorMelt(enabled ? shell.MeltFraction : meltedTiles / Mathf.Max(1, equatorTiles));
            heating = false;
        }

        public void SelectTool(SurfaceTool next)
        {
            if (Volume != null || tool == next) return;
            tool = next;
            heating = false;
            plants.Clear();
            shell?.ClearBrush();
            geometry.Highlight(null, false);
            planet.SetTool(tool);
        }

        public void Tick(float dt, Camera camera)
        {
            if (continuous != planet.ContinuousIce) SwitchMode(planet.ContinuousIce);
            bool pressed = InputCompat.WasLeftMousePressedThisFrame();
            bool held = InputCompat.IsLeftMousePressed();
            bool blocked = planet.MenuOpen || UiInputRuntime.IsPointerOverInteractiveUi();
            if (planet.MenuOpen) heating = false;
            else
            {
                if (InputCompat.WasNumberKeyPressedThisFrame(1)) SelectTool(SurfaceTool.Melt);
                if (InputCompat.WasNumberKeyPressedThisFrame(2)) SelectTool(SurfaceTool.Moss);
                if (InputCompat.WasNumberKeyPressedThisFrame(3)) SelectTool(SurfaceTool.Grass);
            }
            // A drag started on a menu or slider must never turn into a brush stroke.
            if (pressed) heating = !blocked;
            if (!held || !Application.isFocused) heating = false;

            if (tool != SurfaceTool.Melt)
            {
                var pointer = InputCompat.GetMousePosition();
                if (blocked || camera == null) plants.Clear();
                else plants.Aim(camera.ScreenPointToRay(pointer), tool, heating ? dt : 0);
                return;
            }

            if (continuous)
            {
                var pointer = InputCompat.GetMousePosition();
                if (camera != null && !blocked && picker.Raycast(camera.ScreenPointToRay(pointer), out var contact, Mathf.Infinity))
                {
                    var direction = planet.transform.InverseTransformPoint(contact.point).normalized;
                    bool allowed = Mathf.Abs(direction.y) <= latitudeLimit;
                    float amount = heating && allowed ? dt * planet.MeltPower / seconds : 0f;
                    shell.Brush(direction, planet.MeltRadius, amount, sciencePerFragment);
                }
                else
                {
                    shell.ClearBrush();
                }
                return;
            }

            Tile hover = null;
            RaycastHit hit = default;
            if (camera != null && !blocked && planet.TryGetTileAtPointer(out var candidate, out hit)
                && !cleared[candidate.Index])
                hover = candidate;

            bool melt = heating && hover != null && Mathf.Abs(hover.Center.normalized.y) <= latitudeLimit;
            geometry.Highlight(hover, melt);
            if (melt && dt > 0)
                Heat(hover, planet.transform.InverseTransformPoint(hit.point), dt * planet.MeltPower / seconds);
        }

        private IcePatch Patch(Tile tile, out bool newPatch)
        {
            int id = tile.Index;
            var patch = patches[id];
            newPatch = patch == null;
            if (newPatch)
            {
                patch = recycled.Count > 0 ? recycled.Pop() : new IcePatch(geometry.AllocateSlot());
                patch.Split(tile, geometry);
                patches[id] = patch;
                geometry.HideCap(tile);
            }

            return patch;
        }

        private bool Heat(Tile tile, Vector3 hit, float amount)
        {
            var patch = Patch(tile, out bool newPatch);
            float previous = patch.Progress;
            if (!patch.Melt(hit, amount, planet.MeltRadius, out int completed) && !newPatch) return false;
            if (completed > 0) planet.Currency.Add(completed * sciencePerFragment);
            Commit(patch, previous, newPatch, completed > 0);
            return true;
        }

        private void Commit(IcePatch patch, float previous, bool newPatch, bool expose)
        {
            int id = patch.TileIndex;
            meltedTiles += patch.Progress - previous;
            planet.SetEquatorMelt(meltedTiles / Mathf.Max(1, equatorTiles));
            if (expose)
            {
                for (int i = 0; i < patch.Count; i++)
                {
                    ref var chip = ref patch.Chips[i];
                    if (chip.heat < 1 || chip.exposed) continue;
                    plants.Map.Raster(layer, patch.Points[chip.a], patch.Points[chip.b], patch.Points[chip.c], Vector3.one);
                    chip.exposed = true;
                }
            }
            geometry.Upload(patch, newPatch);
            if (patch.Progress < 1f) return;

            cleared[id] = true;
            patches[id] = null;
            recycled.Push(patch);
        }

        public void Dispose()
        {
            Volume?.Dispose();
            geometry?.Dispose();
            shell?.Dispose();
            plants?.Dispose();
        }
    }
}
