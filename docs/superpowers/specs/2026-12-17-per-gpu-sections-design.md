# A section for every graphics card

## Why

On a PC with a Ryzen and an RTX 5080 the "GPU" section showed the Ryzen's built-in graphics (load 0%): the overlay
had one section for "the" graphics card and one for "the" integrated graphics, and took the first device of each
kind. The user wants no common graphics section: every graphics card, built in or not, gets its own section with its
temperature, load, clock, power and sensors.

## Approaches

- **Sections by role** (`gpu`, `gpu2`, `igpu`): keys stay short, but a section changes its card when cards are added
  or removed, and the choice inside it then points at the wrong card.
- **Sections by device (chosen).** The key of a section is the id of its card (`/gpu-nvidia/0`). The choice stays
  with its card; a card that is gone keeps its section in the file and shows nothing.

## Design

- **Sections.** The settings window and both panels list one section per graphics card found, in the place of the old
  "Graphics card" and "Integrated graphics": first the cards, then built-in graphics. Values: Temperature, Load, Clock,
  Power (Clock off by default in Cards), plus every sensor of that card.
- **Names.** The settings window shows the full name ("NVIDIA GeForce RTX 5080"). The panels show a short model name:
  vendor words, "(TM)", "(R)" and "Graphics" are dropped ("RTX 5080", "Radeon 780M", "UHD 770", "RX 9070 XT"); a
  built-in graphics without a model is "<name> iGPU" ("Radeon iGPU"). Two cards with the same name get "#2".
- **Look.** Cards use teal, built-in graphics the neutral colour, as before.
- **Defaults.** Cards on, built-in graphics off, as before.
- **settings.json.** In `minimalRows`, `cardsItems`, `minimalSensors`, `cardsSensors` and `cardsGraphs`, a section is
  the card's id. The old keys keep working: `gpu` stands for every graphics card and `igpu` for every built-in
  graphics that is not listed by its own id, in that place. The defaults keep `gpu`. The first change in the settings
  window to a panel writes that panel's `gpu`/`igpu` out as ids. `thresholds.gpu` stays common to all cards.
- **12V-2x6 connector** stays a section of its own.
- **Temperature** of a section is the card's "GPU Core" sensor. Built-in AMD graphics have none: the cell is empty, and
  its "GPU VR SoC" can be chosen as a sensor.

## Not in scope

- Several graphs per card, choosing which temperature is "the" temperature.
