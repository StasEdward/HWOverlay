# Cards side by side

## Why

The Cards panel is always one column. The user wants to lay the cards out horizontally as well, chosen while
arranging the panels ("Move and resize", Ctrl+Alt+M), for example as a row along the bottom of a wide screen.

## Approaches

- **A toggle "column / row"** in the tray menu or the settings window: nothing familiar changes, but only two
  layouts, and not chosen by dragging.
- **Sides change the layout, corners the size (chosen).** Dragging a side reflows the cards into more or fewer
  columns, live; dragging a corner scales the panel as before. Sides no longer scale.

## Design

- **Left or right side:** the number of columns follows the width: 1 (as today) up to one row of all the cards.
- **Top or bottom side:** the number of columns whose height is nearest to the dragged height.
- **Corners:** scale, as before.
- **Grid:** cards go left to right, then on to the next line; a line is as tall as its tallest card and the cards are
  aligned to its top. The list card stays last.
- **Screen:** the panel never grows past the screen; a layout too wide for it gets smaller, as a too tall one does
  today.
- **settings.json:** `cards.columns`, default 1, saved when the mouse is released, like the place and size.
