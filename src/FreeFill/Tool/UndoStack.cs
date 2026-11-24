using System.Collections.Generic;
using FreeFill.Data;
using UnityEngine;

namespace FreeFill.Tool
{
    /// <summary>Undo and redo of fill edits.</summary>
    public static class UndoStack
    {
        // Maximum number of undo steps.
        private const int Capacity = 100;

        // Undo and redo history.
        private static readonly List<IUndoCommand> undoList = new List<IUndoCommand>();
        private static readonly List<IUndoCommand> redoList = new List<IUndoCommand>();

        /// <summary>True when there is something to undo.</summary>
        public static bool CanUndo => undoList.Count > 0;

        /// <summary>True when there is something to redo.</summary>
        public static bool CanRedo => redoList.Count > 0;

        /// <summary>Executes a command and records it.</summary>
        public static void Do(IUndoCommand cmd)
        {
            cmd.Redo();
            Record(cmd);
        }

        /// <summary>Records a command whose effect has already been applied (for example after a drag).</summary>
        public static void Record(IUndoCommand cmd)
        {
            undoList.Add(cmd);
            if (undoList.Count > Capacity)
                undoList.RemoveAt(0);
            redoList.Clear();
        }

        /// <summary>Undoes the last step.</summary>
        public static void Undo()
        {
            if (undoList.Count == 0)
                return;
            IUndoCommand cmd = undoList[undoList.Count - 1];
            undoList.RemoveAt(undoList.Count - 1);
            cmd.Undo();
            redoList.Add(cmd);
            FreeFillUI.ValidateSelection();
            FreeFillUI.SyncStyleFromSelected();
        }

        /// <summary>Redoes the last undone step.</summary>
        public static void Redo()
        {
            if (redoList.Count == 0)
                return;
            IUndoCommand cmd = redoList[redoList.Count - 1];
            redoList.RemoveAt(redoList.Count - 1);
            cmd.Redo();
            undoList.Add(cmd);
            FreeFillUI.ValidateSelection();
            FreeFillUI.SyncStyleFromSelected();
        }

        /// <summary>
        /// Records a style change; consecutive changes of the same fill are merged into one step.
        /// </summary>
        private static float lastStyleChange;

        public static void MergeStyleChange(FillRegion region, DecalStyle after)
        {
            if (undoList.Count > 0)
            {
                StyleChangedCommand last = undoList[undoList.Count - 1] as StyleChangedCommand;
                // Changes made in quick succession (dragging a slider) are one step; a pause starts a new one.
                if (last != null && last.BelongsTo(region) && Time.unscaledTime - lastStyleChange < 0.8f)
                {
                    lastStyleChange = Time.unscaledTime;
                    last.UpdateAfter(after);
                    return;
                }
            }
            lastStyleChange = Time.unscaledTime;
            Do(new StyleChangedCommand(region, region.Style.Clone(), after));
        }

        /// <summary>Forgets the whole history.</summary>
        public static void Clear()
        {
            undoList.Clear();
            redoList.Clear();
        }
    }

    /// <summary>A reversible edit.</summary>
    public interface IUndoCommand
    {
        void Undo();
        void Redo();
    }

    /// <summary>Adds a fill.</summary>
    public class AddRegionCommand : IUndoCommand
    {
        private readonly FillRegion region;

        public AddRegionCommand(FillRegion region) { this.region = region; }

        public void Redo()
        {
            RegionManager.Regions.Add(region);
            region.Dirty = true;
            RegionManager.NotifyRegionChanged(region);
        }

        public void Undo()
        {
            RegionManager.Regions.Remove(region);
            region.ReleaseRender();
            Decorations.Remove(region);
            RegionManager.NotifyRegionChanged(region);
        }
    }

    /// <summary>Removes a fill and puts it back at the same index on undo.</summary>
    public class RemoveRegionCommand : IUndoCommand
    {
        private readonly FillRegion region;
        private readonly int index;

        public RemoveRegionCommand(FillRegion region)
        {
            this.region = region;
            this.index = RegionManager.Regions.IndexOf(region);
        }

        public void Redo()
        {
            RegionManager.Regions.Remove(region);
            region.ReleaseRender();
            Decorations.Remove(region);
            RegionManager.NotifyRegionChanged(region);
        }

        public void Undo()
        {
            if (index >= 0 && index <= RegionManager.Regions.Count)
                RegionManager.Regions.Insert(index, region);
            else
                RegionManager.Regions.Add(region);
            region.Dirty = true;
            RegionManager.NotifyRegionChanged(region);
        }
    }

    /// <summary>Changes the style of a fill.</summary>
    public class StyleChangedCommand : IUndoCommand
    {
        private readonly FillRegion region;
        private readonly DecalStyle before;
        private DecalStyle after;

        public StyleChangedCommand(FillRegion region, DecalStyle before, DecalStyle after)
        {
            this.region = region;
            this.before = before;
            this.after = after;
        }

        public bool BelongsTo(FillRegion r) { return ReferenceEquals(region, r); }
        public void UpdateAfter(DecalStyle newAfter) { after = newAfter; }

        public void Redo() { region.Style = after; region.Dirty = true; }
        public void Undo() { region.Style = before; region.Dirty = true; }
    }

    /// <summary>Changes vertices and curve handles of a fill.</summary>
    public class VerticesChangedCommand : IUndoCommand
    {
        private readonly FillRegion region;
        private readonly List<Vector3> before;
        private readonly List<Vector3> after;
        private readonly List<Vector3?> handlesBefore;
        private readonly List<Vector3?> handlesAfter;

        public VerticesChangedCommand(FillRegion region, List<Vector3> before, List<Vector3> after)
            : this(region, before, after, null, null)
        {
        }

        public VerticesChangedCommand(FillRegion region, List<Vector3> before, List<Vector3> after,
            List<Vector3?> handlesBefore, List<Vector3?> handlesAfter)
        {
            this.region = region;
            this.before = before;
            this.after = after;
            this.handlesBefore = handlesBefore;
            this.handlesAfter = handlesAfter;
        }

        public void Redo() { Apply(after, handlesAfter); }
        public void Undo() { Apply(before, handlesBefore); }

        /// <summary>Replaces points and handles of the fill and marks it for rebuilding.</summary>
        private void Apply(List<Vector3> pts, List<Vector3?> hs)
        {
            region.Points = new List<Vector3>(pts);
            region.Handles = hs != null ? new List<Vector3?>(hs) : new List<Vector3?>();
            region.EnsureHandles();
            region.Dirty = true;
        }
    }

    /// <summary>Several commands undone and redone as one step.</summary>
    public class CompositeCommand : IUndoCommand
    {
        private readonly List<IUndoCommand> commands;

        public CompositeCommand(List<IUndoCommand> commands)
        {
            this.commands = commands;
        }

        public void Redo()
        {
            for (int i = 0; i < commands.Count; i++)
                commands[i].Redo();
        }

        public void Undo()
        {
            for (int i = commands.Count - 1; i >= 0; i--)
                commands[i].Undo();
        }
    }
}
