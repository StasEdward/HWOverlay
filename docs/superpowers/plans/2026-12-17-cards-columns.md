# Cards columns Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Lay the cards out in a grid whose number of columns is chosen by dragging a side of the panel.

**Architecture:** Grid geometry in Core (`CardGrid`), card heights from `CardsRenderer`, the drag in `App.Constrain`.

**Tech Stack:** .NET 10, C#, xUnit, Win32 (WM_SIZING).

**Spec:** `docs/superpowers/specs/2026-12-17-cards-columns-design.md`

## Global Constraints

- One column and no `columns` in the file look exactly as today.
- Corners keep scaling with the proportions kept; sides of Minimal and Full are unchanged.

## Review Focus

- More columns in the file than cards: as many columns as cards.
- The number of cards changes (a card appears or goes): the grid follows, no gap left.
- A row too wide for the screen: the panel gets smaller instead of leaving the screen.
- Releasing the mouse saves the columns and keeps the scale.

---

### Task 1: Grid geometry and the setting

**Files:** create `src/HWOverlay.Core/CardGrid.cs`; modify `src/HWOverlay.Core/Settings/AppSettings.cs`;
tests `tests/HWOverlay.Core.Tests/CardGridTests.cs`, `SettingsStoreTests.cs`.

**Produces:** `ViewSettings.Columns : int?` (written only when set, at least 1);
`CardGrid.Place(IReadOnlyList<SizeD> items, int columns, double gap) : (IReadOnlyList<PointD> At, SizeD Size)`;
`CardGrid.ColumnsForWidth(double width, double itemWidth, double gap, int count) : int`;
`CardGrid.ColumnsForHeight(IReadOnlyList<SizeD> items, double height, double gap) : int`.

- [ ] Tests: 3 items 600 wide of heights 308, 308, 400 with gap 20 → 1 column 600×1056, 2 columns 1220×728,
  3 columns 1840×400; columns above the count act as the count; widths 600→1, 1240→2, 1900→3, 5000→3;
  height 740→2, 2000→1, 300→3; file `{ "cards": { "columns": 3 } }` reads 3, `0` reads 1, default writes nothing.
- [ ] Implement, run, commit.

### Task 2: Drawing and dragging

**Files:** `src/HWOverlay.App/Rendering/CardsRenderer.cs`, `src/HWOverlay.App/App.cs`; tests in `ArrangeTests.cs`.

- [ ] Tests: dragging the right side to twice the width gives two columns, the same scale, a lower panel, and
  saves `columns: 2`; dragging the bottom side back to the old height gives one column; the corner scales (the
  existing side test moves to the corner).
- [ ] `CardsRenderer.Measure/Draw` take the number of columns; `App.Constrain` picks the columns for a side and
  keeps the scale, `OnArranged` saves them; `RenderCards` uses `cards.columns`.
- [ ] Run all tests, commit.

### Task 3: Documentation and a look

- [ ] README: arranging section and the `columns` key.
- [ ] Demo with `columns` 1, 2 and 4 on the user's sensors; check the pictures.
- [ ] Commit.
