# Player Faces

If you want to change how Shepard looks partway through a playthrough, all you need is your save. You can edit the face you already have, import a headmorph you've downloaded or start from scratch. There's no need to go via Trilogy Save Editor.

For setup and a tour of the editor, see [Getting Started](GETTING-STARTED.md).

## Edit Shepard in a career save

1. Open the `.pcsav` you want to edit through **File → Open File**, or drag it onto the window. [Here's where to find your saves](GETTING-STARTED.md#wheres-my-shepard).
2. If you've made a custom Shepard, their face will load automatically. If you're playing as default Sheploo or FemShep, MFE will offer to create a new custom face for you. This starts you off with the character creator's defaults. Your save stays as it is until you choose to save your changes.
3. Pick a category under **Features** on the right and adjust the sliders, colours or textures. You can rotate the head by dragging with the left mouse button.
4. Choose **File → Save File** (Ctrl+S) to update the save you opened, or **File → Save As** (Ctrl+Shift+S) to keep a separate copy.
5. Load that save in game to check the result. Other saves in the same career will still have your old face.

![Shepard career save with the face, Features controls and hair selectors visible](images/player-workspace.png)

### Making changes

The **Features** tab groups the controls for the face. Morph sliders can be used to adjust its shape, while material sliders, colours and textures can be changed in the relevant categories. The available controls depend on the face being edited.

In **Features**, use **Hair Mesh** to pick a hairstyle and **Other Mesh** for accessories. Untick **Hair / Accessory** above the preview if you want to see what you're doing behind that fringe. Tick it again to bring the hair back.

If MFE can't find a hairstyle or accessory from your save, it'll let you know. You can still edit the rest of the face. Leave the missing hair or accessory alone and MFE will keep your original choice in the save.

A few small adjustments are a good starting point, and anything you're unhappy with can be taken back with **Undo** (Ctrl+Z). The **Bones** tab is for more advanced editing and isn't needed for the steps in this guide. The everyday controls and preview settings are covered in [Editing Faces](EDITING-FACES.md).

### Preview Renegade scars

Ever wondered what your Paragon Shepard would look like if you'd punched a few more people? In LE2 and LE3, drag the slider on the right of the preview **up** to fill the red part of the bar. The scars get progressively worse and the eyes start to glow. Drag it back down to heal them.

![Shepard's scars deepen and his eyes glow as the red part of the Paragon/Renegade bar fills](images/alignment-scars.gif)

When you open a career save, MFE uses the information in that save to work out which of the five stages to show. If you open a headmorph on its own, the slider starts in the middle.

**This is just a preview.** The percentages show the position of the slider. Moving it won't change your Paragon or Renegade points or give Shepard permanent scars. In game, the scars depend on the scores in your save.

If you've already healed the scars with the cosmetic surgery research upgrade, MFE shows the healed face and hides the slider. LE1 doesn't have this system at all.

### Restore the default Shepard head

To remove a custom head from a career save, right-click Shepard's face and choose **Delete Morph**, then confirm. This immediately saves the currently open PCSAV and closes the workspace. The game will use the default Shepard head instead.

If you'd like a backup first, use **Save As** to make a separate copy, then reopen the save you want to change before deleting the morph.

## Use an existing headmorph

An exported headmorph can be used as a starting point, whether it came from your own save or was downloaded elsewhere. Trilogy Save Editor (TSE) exports full headmorphs as `.ron` files. Gibbed exports from the original Mass Effect 2 and 3 use `.me2headmorph` and `.me3headmorph`, respectively.

### Apply a RON to a career save

The headmorph should be for the same game and Shepard gender as the destination savegame.

1. Open the `.pcsav` you want to use. If MFE offers to create a new headmorph, accept.
2. Right-click Shepard in the **Face Browser**, choose **Import Morph Face** and pick the full headmorph `.ron` file.
3. Check the face in the preview and make any further changes you fancy.
4. **Save File** (Ctrl+S) writes the new face into your career save. Use **Save As** (Ctrl+Shift+S) if you'd like a separate copy.

![Shepard's right-click menu with Import Morph Face and Export Morph Face](images/player-face-menu.png)

### Open a headmorph on its own

The headmorph can be opened through **File → Open File** (Ctrl+O). When prompted, select the matching LE game and give the imported face a name. Files exported by MFE may already contain the game information, so the prompts vary depending on the file. An untagged LE1/LE2 RON can require you to choose which game it belongs to.

For a Gibbed file, **LE2** is selected for `.me2headmorph` or **LE3** for `.me3headmorph`. This brings your old original-trilogy headmorph into LE2/LE3.

Once opened, the face can be edited in the same way as a career head. A full `.ron` can then be saved with **Export Morph Face** in the face's right-click menu and applied using [Apply a RON to a career save](#apply-a-ron-to-a-career-save). The exported RON can also be imported into a save using Trilogy Save Editor. To use a ME2 Gibbed headmorph in LE1, open it as LE2 first and then use **Convert Morph** as described below.

An opened full RON can be saved back to its source with **Save File**, or written to a separate RON with **Save As**. Exporting a RON creates a separate headmorph file; it doesn't change a career save by itself.

## Convert Shepard to another game

Build the mesh/texture databases for both games. Open your Shepard, right-click their name in the **Face Browser** and choose **Convert Morph**. Select the game you're moving to and save the new RON.

For example, if you're taking your LE2 Shepard into LE3, open your **LE3 save** and [import the converted RON](#apply-a-ron-to-a-career-save). This only brings the face across. Your class and story progress stay as they were in the LE3 save.

### What carries across?

MFE checks whether the original game's sliders can reproduce the highest-detail version of your head (LOD0), then transfers those sliders and any manual bone edits. A sculpt can have the same slider values as a vanilla head and still look completely different. If MFE can't reproduce the shape or the skeletons are incompatible, it may stop the conversion to preserve your original work. If you've sculpted the head yourself, see [Using your own starting heads](#using-your-own-starting-heads-advanced) below.

Some female hairstyles work a little differently in LE3. The **Split Side** slider only affects the versions of the head you see from further away, so MFE resets it when converting to LE3. Check the hair and scalp on the converted face.

Cross-game conversion transfers the hairstyle and uses the textures from its material in the target game. If a modded hairstyle needs a texture override, apply it explicitly to the converted head.

If you're converting a sculpted female Shepard from LE1 to LE3, you can tick **Approximate baked shape**. MFE will try the usual conversion first. If that fails, it'll use the shape of the face you see up close (LOD0), taking bone edits into account. Have a good look at the eyes and mouth afterwards. The less detailed versions of the head still use LE3's sliders.

### Using your own starting heads (advanced)

If you made your own versions of the same head for two games, MFE can use those as starting points. For example, for a female head built on your own LE1 and LE3 sculpts, place copies of the two original, unedited full Player RONs here.

```text
%APPDATA%\LE BioMorphFace Editor\PlayerBaselines\MyShepard\human-female\LE1.ron
%APPDATA%\LE BioMorphFace Editor\PlayerBaselines\MyShepard\human-female\LE3.ron
```

Choose your own folder name in place of `MyShepard`. Use `human-male` for a male head and `LE2.ron` for an LE2 reference. The folder groups the heads you intend as counterparts. MFE checks that the source reference and sliders reproduce the edited face before applying those edits to the target reference. A similar-looking head can still have different vertex positions and fail that check.

## Import a sculpted Player head

Open the **PSK**, **PSKX**, **glTF** or **GLB** through **File → Open File**. Choose the game the head was made for and give it a name. Keep any `.bin` file beside the `.gltf`.

For a **Legendary Explorer** BioMorphFace glTF or GLB export, you can leave the hair, accessories and lower LODs in the scene. MFE looks for a single base head and reads its highest-detail mesh (LOD0). Choose the hair and accessories you want in **Features** afterwards. For a mesh exported by **MFE**, keep the matching [`.mfe.json` file](SAVING-EXPORTING-AND-CONVERSION.md#export-a-mesh-for-external-editing) with it.

If MFE can match the mesh to Shepard's head, it keeps your sculpt and hides the face shape sliders. You can still edit materials and use **Bones** when the rig supports it. Right-click the face and choose **Export Morph Face** to [apply it to a career save](#apply-a-ron-to-a-career-save).

If it opens in a [Custom Mesh Workspace](CUSTOM-MESHES.md) instead, check that you chose the right game and that your modelling tool hasn't changed the head's topology or vertex order.

## Create a new player face

A new face is started through **File → New Player Morph**. Once the game and gender have been selected and a name entered, a face based on the game's player defaults will be opened for editing.

When you're happy with the face, right-click it and choose **Export Morph Face**. You can then [apply the RON to a career save](#apply-a-ron-to-a-career-save) in MFE. You can also use Trilogy Save Editor if you prefer.

[Back to the documentation](../README.md#documentation)
