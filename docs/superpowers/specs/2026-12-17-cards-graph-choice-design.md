# Choosing the graph sensor of the Cards panel

## Why

The Cards panel draws a graph only for the processor and the graphics cards, and always of the same value:
the package or core temperature, or the load when the temperature is not chosen. The user wants to watch
another value over time (the GPU hot spot, power, a water temperature on the motherboard) and to mark in the
configuration which sensor is drawn as a graph.

## Approaches

- **Only the processor and graphics cards.** In those three cards the user picks which value or sensor is drawn.
  Simple, but a motherboard temperature or a fan can never get a graph.
- **Any category (chosen).** Every category of the Cards panel can have one sensor marked as its graph.
  For the processor and graphics cards it replaces today's choice. Any other category gets a card of its own with
  that graph, and the rest of the category stays in the list card.

## Design

- **Configuration.** A new `cardsGraphs` object in `settings.json`: category key to one item, either a ready-made
  value of the category (`temp`, `load`, `power`, `clock` for `cpu`, `gpu`, `igpu`) or a sensor id. A category that
  is not there behaves as today. The marked item is shown even if it is not in `cardsSensors`; the category must be
  turned on in `cardsItems`.
- **Settings window, Cards tab.** Right click on a value or a sensor: "Show as graph". The marked item reads
  "(graph)" and is checked. One graph per category: marking another item moves the mark. Unchecking the marked item,
  or "Show as graph" on it again, removes the mark. Resetting the panel clears the marks.
- **Card.** Title "<name>, last 60 s"; the big number is the drawn value, coloured by the thresholds for temperatures
  as today. For the processor and graphics cards the other chosen values stay with the card: load and power on the
  right, the temperature and the clock as lines below the graph when they are not the drawn value. A card of another
  category has no lines below the graph.
- **Scale.** Percent (load, level): always 0–100. Temperature: by the data, at least 20 °C wide. Anything else: by
  the data, at least 10 % of the value wide (and at least 1), so small changes do not look like jumps.
- **Timing.** A sensor is kept for the graph at the poll period of its device (fast, board or storage), so a slowly
  polled disk still draws a line.

## Not in scope

- More than one graph per category, graphs in the Minimal or Full panels, a choice of the time window.

## Left to the builder

- Colour of the new cards (neutral), shrinking a long big number so it does not run into the values on the right.
