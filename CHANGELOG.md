# Changelog

All notable changes to Recolor are listed here, newest first.

## 1.3.1

- **Palette swap**, a new section: every colour of the image in a table, each changing to the one you pick. The Keep colours stay.
  - **Import...** puts a .hex, .gpl, .pal, .json or Adobe .ase palette in the table, such as the ones from Lospec or Aseprite, and **Export...** saves the colours as HEX, JSON, ASE or GPL. **Match by** sets how the image takes an imported palette: by the closest colour, by brightness or by index. Smooth edges blend the new colours.
  - **Save table as** keeps tables for each image, to go back to with a click.
  - With something selected on the image, the new colours go only there, and a line in the section says it's **Masked**. With nothing selected, they go in the whole image.
- **Keep**, in the settings: colours that never change and are never selected, such as the outline, the skin or the eyes. Click **Add**, then the colour on the original image. **Keep tolerance** sets how close another tone has to be to stay with it, and each image has its own.
- The settings are in three blocks of colour: From and To, Keep, and how the colours are matched.

## 1.3.0

- Fixed errors in the Console when the file of the open image is deleted. What was made of it stays in the window.
- The Help window lists what Recolor Pro has now, Palette swap included.

## 1.2.7

- No changes to Recolor itself: this version improves a Recolor Pro feature.

## 1.2.6

- Fixed an error in the Console (*EndLayoutGroup: BeginLayoutGroup must be called first*) when pressing Esc or undoing with the colour picker open.

## 1.2.5

- The Help window has **Report a bug** and **Suggest a feature**, each opening an email of its own, and shows the address to copy when no email app opens.

## 1.2.4

- **Tools > Recolor > Help** links to the Asset Store: **Leave a review** opens Recolor's reviews, and the Recolor Pro button opens its page.

## 1.2.3

- **Tools > Recolor > Open demo** opens the demo scene and selects its README.

## 1.2.2

- A demo, in **Packages > Recolor > Demo**: the watermelon as one sprite and as an 8-frame walk cycle, a scene showing both, and a README that walks through the features on them. It replaces the empty Demo sample.

## 1.2.1

- No changes to Recolor itself: this version adds a demo to Recolor Pro.

## 1.2.0

- No changes to Recolor itself: this version adds Recolor Pro features.

## 1.1.2

- The settings sit in a box titled **Settings**, with a little room between the colours, the matching settings and saving.
- **Save as new image** stands out, in bold, and its tooltip shows the name it saves. The **File name** moved under the **▾** button beside it, open to start with, and **Overwrite original** is on its own line below.
- The To colour field lines up with the From colour field.

## 1.1.1

- No visible changes to Recolor itself: it now lets Recolor Pro draw each of its sections in a box.

## 1.1.0

- No changes to Recolor itself: this version adds a Recolor Pro feature.

## 1.0.2

- No changes to Recolor itself: this version adds a Recolor Pro feature.

## 1.0.1

- **File name** for Save as new image, with a small mode picker button:
  - **Suffix** (the default): the image's name, then your text, which starts as `_recolored`. Change it to `_blue` to save `hero_blue.png`.
  - **Prefix:** your text, then `_recolored`: `villain` saves `villain_recolored.png`.
  - **Custom name:** your text only.
- Each image keeps its own file name, found by its GUID so it survives a rename or a move, and stored in `ProjectSettings/RecolorFileNames.json`.
- When the file name is already taken, a note under the field says which name the image is saved as.

## 1.0.0

First release.

- Swap one colour of an image for another while keeping its shading.
- Clean edges: anti-aliased pixels are split into the colours they mix, so no fringe of the old colour is left.
- Keep shading: every shade keeps its distance when the new colour would push some past the limit.
- Recolour the whole image, or only the parts you click (non-contiguous, contiguous or single pixel).
- Sprite sheets: a clicked part never spills into the next frame, and Animate frames plays the recoloured frames.
- Save as a new image with the original's import settings, sprites renamed after the new file, or overwrite the original.
- Help window with the version, links and Create bug report.
