# Text colour of the Cards panel

## Why

The text of the cards is near white (values) and grey (titles and labels), fixed in the code. The user wants to
choose the colour of the text on the cards.

## Approaches

- **Two colours, values and labels apart:** keeps labels quieter than numbers, two settings to pick.
- **One colour for all text (chosen by the user):** one setting; titles, labels and values all take it.

## Design

- **Scope:** the Cards panel only. Minimal and Full keep their colours.
- **settings.json:** `cards.textColor`, `"#RRGGBB"` (the `#` may be left out). Missing or not a colour: today's
  colours (near white values, grey labels).
- **What takes it:** titles, labels, values and the separators between values. Warnings stay yellow and critical
  values red. A value that is out of date (a disk not read for a while) takes the colour at 60 % opacity instead of
  grey. Graph lines and the connector's limit line keep their colours.
- **Settings window, Cards tab:** "Text colour…" opens the Windows colour dialog, a swatch shows the current colour,
  "Default colour" removes the setting. Changes show at once, like the rest of the window.
