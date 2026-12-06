using System;
using System.Collections.Generic;
using System.Linq;
using Naturplay.Tex;
using NaturplayCalculator.Expressions;

namespace NaturplayCalculator.Input
{
    public sealed class FormulaSelection
    {
        public int Start { get; internal set; }
        public int Length { get; internal set; }
        public TexEditRegion Region { get; internal set; }
        public FormulaCaretSlot Anchor { get; internal set; }
        public FormulaCaretSlot Focus { get; internal set; }
    }

    public sealed partial class FormulaCaretMap
    {
        /// <summary>Selects within one editable row. Crossing structural rows
        /// expands to complete operands so replacement cannot cut a fraction,
        /// exponent, radical or matrix cell's serialization in half.</summary>
        public FormulaSelection SelectBetween(FormulaCaretSlot anchor, FormulaCaretSlot focus)
        {
            // Rendering a result, resizing or changing appearance replaces the
            // map without moving the user's anchor. Rebind by structural identity
            // before comparing traversal order; reference identity is not stable.
            anchor = RebindSelectionSlot(anchor);
            focus = RebindSelectionSlot(focus);
            var row = anchor.Geometry.Row;
            if (!row.Equals(focus.Geometry.Row))
            {
                row = layout.Document.Descendants().Where(n => n.Kind == TexKind.Row
                    && ContainsRow(n, anchor) && ContainsRow(n, focus))
                    .OrderBy(n => n.ContentSpan.Length).First().ContentSpan;
                bool forward = Slots.ToList().IndexOf(anchor) <= Slots.ToList().IndexOf(focus);
                anchor = ProjectToRow(anchor, row, !forward);
                focus = ProjectToRow(focus, row, forward);
            }
            var region = row.Equals(layout.Document.Root.ContentSpan) ? null
                : formula.EditRegions.Where(r => Contains(r, row)).OrderBy(r => r.TexLength).FirstOrDefault();
            int start = Math.Min(anchor.TextIndex, focus.TextIndex);
            return new FormulaSelection { Start = start, Length = Math.Abs(anchor.TextIndex - focus.TextIndex),
                Region = region, Anchor = anchor, Focus = focus };
        }

        private FormulaCaretSlot RebindSelectionSlot(FormulaCaretSlot slot) => Slots.FirstOrDefault(s =>
            s.TextIndex == slot.TextIndex && s.Geometry.Offset == slot.Geometry.Offset
            && s.Geometry.Row.Equals(slot.Geometry.Row)) ?? FromText(slot.TextIndex);

        private FormulaCaretSlot ProjectToRow(FormulaCaretSlot slot, TexSpan row, bool after)
        {
            if (slot.Geometry.Row.Equals(row)) return slot;
            var candidates = Slots.Where(s => s.Geometry.Row.Equals(row));
            return after ? candidates.Where(s => s.Geometry.Offset >= slot.Geometry.Offset).OrderBy(s => s.Geometry.Offset).First()
                : candidates.Where(s => s.Geometry.Offset <= slot.Geometry.Offset).OrderByDescending(s => s.Geometry.Offset).First();
        }

        /// <summary>Shift-arrow moves between atoms in the current row. At an
        /// operand boundary the selection can expand to its enclosing structure.</summary>
        public FormulaCaretSlot MoveSelection(FormulaCaretSlot current, int direction)
        {
            var row = Slots.Where(s => s.Geometry.Row.Equals(current.Geometry.Row));
            var next = direction < 0 ? row.Where(s => s.Geometry.Offset < current.Geometry.Offset).OrderByDescending(s => s.Geometry.Offset).FirstOrDefault()
                : row.Where(s => s.Geometry.Offset > current.Geometry.Offset).OrderBy(s => s.Geometry.Offset).FirstOrDefault();
            return next ?? Move(current, direction);
        }

        public IReadOnlyList<TexRect> SelectionBounds(int start, int length)
        {
            if (length <= 0) return Array.Empty<TexRect>();
            int end = Math.Min(source.Length, start + length);
            var ranges = formula.SourceMap.Where(r => r.InputStart < end && r.InputStart + r.InputLength > start).ToArray();
            var result = new List<TexRect>();
            foreach (var command in layout.Commands)
            {
                bool selected = start == 0 && end == source.Length || ranges.Any(r =>
                    command.Span.Start >= r.TexStart && command.Span.End <= r.TexStart + r.TexLength
                    || command.Kind != TexDrawKind.Glyph && command.Span.Start == r.TexStart);
                if (!selected) continue;
                var bounds = command.Bounds;
                if (command.Points.Count > 0)
                {
                    double left = command.Points.Min(p => p.X), top = command.Points.Min(p => p.Y);
                    bounds = new TexRect(left, top, command.Points.Max(p => p.X) - left, command.Points.Max(p => p.Y) - top);
                }
                if (bounds.Width > 0 || bounds.Height > 0) result.Add(bounds);
            }
            return result;
        }
    }
}
