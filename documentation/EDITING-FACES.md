# Editing Faces

Once a face has been loaded, its appearance can be adjusted in the **Face Editor** on the right, with the result shown in the live preview. If you haven't opened a face yet, start with [Getting Started](GETTING-STARTED.md). For Shepard career saves and player headmorphs, see [Player Faces](PLAYER-FACES.md).

The controls offered depend on the face and the workspace. If a control isn't available, that doesn't necessarily mean anything has gone wrong: some faces or meshes don't support every kind of edit.

![Loaded Shepard face with the Features tab and live preview](images/player-workspace.png)

## Features

The **Features** tab is divided into categories for different parts of the face. For example, under **Eyes** you'll find sliders for the shape of the eyes as well as settings like **Iris Colour**. Exactly what's available depends on whose face you're editing.

On a human face, choose a hairstyle with **Hair Mesh** near the top of **Features**, then open the **Hair** category below it to adjust the shape, colour and textures. Switching meshes clears the previous hair texture override so the new hair can use its own. You can undo that change. The available controls depend on the face and hair.

Values can be changed by dragging a slider, opening a colour wheel, or using a texture dropdown, with the result shown in the preview. For more precise adjustments, a number can be typed into the box beside it. A value can also be changed with the scroll wheel over the number box: the normal step is 0.1, holding **Ctrl** changes it by 1, and holding **Shift** changes it by 10. God help you if you hold Shift.

Values outside the displayed slider range can be typed in, though extremes can produce unusual results.

An edit can be taken back with **Undo** (Ctrl+Z) and reapplied with **Redo** (Ctrl+Y). A slider drag is treated as one edit, so every tiny movement doesn't have to be undone separately.

**Set to Defaults** is a much broader reset: editable morph sliders are set to zero, bone positions are restored to their loaded defaults, and material values and textures are reset to their defaults. It doesn't simply return every setting to the appearance the face had when it was opened. The reset can be undone.

### Extended Sliders

**Extended Sliders** is an advanced option above the preview. BioWare's own faces normally use positive morph values, but the same morph can actually work in both directions. For example, try dragging **Face Thin** past zero and see what happens to the cheeks.

Ticking the box puts zero in the middle of the slider and lets you drag to the left for negative values. The face itself won't change until you move a slider. I'd start with small adjustments, as extreme values can produce some very odd results with both face shapes and materials.

## Repair a face with Fix Morph

If a face's saved shape doesn't match its slider values, MFE may offer **Fix Morph** below **Load Selected Face** in the Face Browser. This rebuilds the face from its current slider values so morph editing can work again.

Click **Fix Morph**, then check the result in the preview. The rebuilt shape can look different from the one you opened; use **Undo** (Ctrl+Z) if you prefer the original. Save or export the face through your normal workflow to keep the repair.

The button only appears when MFE finds a mismatch it can repair. Vorcha and unverified custom geometry don't support this repair.

## Randomising a face

The **Randomise** button at the top of the Face Editor can provide a starting point or a fresh idea. What gets included is chosen with the checkboxes beside the strength controls:

- **Randomise Morphs** includes eligible shape controls.
- **Randomise Materials** includes eligible material changes.
- **Morph Randomisation Strength** and **Material Randomisation Strength** control how much MFE varies the shape and appearance of the face it picks as a starting point. At 0%, you're effectively picking a random vanilla head from the trilogy. You can still get a different face each time you click **Randomise**.

You can adjust the two strengths separately. Some options depend on the face and what's installed. Vorcha, for example, don't have morph sliders, so you can only randomise their materials. If you don't like a roll, click **Undo** or press **Ctrl+Z** to go back to the previous face.

Categories and groups can be kept out of randomisation using the padlocks beside them, so the parts you already like can be left alone. Some groups also have their own **Randomise** button, which rolls just that group; texture buttons operate on eligible paired texture families. The hair mesh can have its own randomise control and lock too. A locked group can be unlocked when you want it included again. Some hairs also include linked scalp textures (such as Braids) and will keep them paired where possible.

**Cursed Mode**, inspired by the Mass Effect Randomiser mod, is for those of you who'd like to find out just how far apart Shepard's eyes can get before they're technically in different star systems. Ticking it enables the available morph and material options. Click **Randomise** to roll the face. Bones can be affected too, where supported.

Humans have a frankly ridiculous number of sliders, so Cursed Mode gets out of hand very quickly. Even 15% can produce an extremely messed up face. At the default 50% you'll usually get a mesh explosion. Aliens tend to survive higher values. **Undo** works on cursed rolls too, though I'd give it a minute so you can finish laughing first.

![Randomisation strengths, Cursed Mode and the hair randomisation lock](images/randomisation-controls.png)

## Looking around the preview

The preview is there to help you inspect your work as you go:

- **Left-drag** to orbit, **middle-drag** to pan, and **right-drag** or use the mouse wheel to zoom.
- **Front**, **¾ View** and **Side** return the camera to those views. **Background** opens a colour picker for the preview background. To restore the background for your current interface theme, click **Use theme default**, then **Apply**.
- The **Material** menu offers **Shaded**, **Unlit** and **Diagnostic** views. Shaded is useful for normal inspection; Unlit shows the face without the preview lighting, while Diagnostic uses colours to distinguish material families.
- The lighting preset icons at the upper-left of the preview offer **Studio**, **High Contrast**, **Warm Interior**, **Cool Night** and **Cinematic**. A face can look quite different under each, so it's useful to check more than one. **Post Processing** toggles the preview's presentation effects, and **Wireframe** shows the mesh structure.
- **Hair / Accessory** shows or hides attachments in the preview. To change what the face actually wears, open **Features → Hair / Accessory Meshes**.
- **LOD** selects which level of detail is shown in the preview. Some LODs are marked **static**, and morph controls may be unavailable for a selected LOD or for features that don't affect it. Choosing an LOD changes the view; it doesn't by itself edit or export the face.

MFE uses the game's own material shaders, but it can't replicate the exact lighting used in each game. Try rotating the head under a couple of different lights to see how the skin, hair and makeup react. It's still worth checking the result in game. Changing the lighting or camera in MFE won't affect anything you save or export.

![Material and LOD selectors with Post Processing, Extended Sliders, Wireframe and Hair / Accessory](images/preview-toolbar.png)

![Background, Front, ¾ View and Side buttons with the five lighting presets on the left](images/preview-camera-controls.png)

The same face under different lighting presets:

![A face cycling through MFE's lighting presets](images/lighting-modes.gif)

On an LE2 or LE3 Shepard, the bar on the right lets you [preview all five stages of Renegade scarring](PLAYER-FACES.md#preview-renegade-scars). This only affects the preview. In game, your Paragon and Renegade scores determine how pronounced the scars are, unless you've healed them with the cosmetic surgery research upgrade.

## Bones (advanced)

The **Bones** tab is for more advanced adjustments and can be left alone while learning the normal Features controls. It is available only where the face has a suitable rig.

Click a bone's name to open its controls. Drag the puck to move the bone left, right, up or down. To move it forwards or backwards, drag **Depth (X +/-)** below the pad or click the pad and use the scroll wheel over it. A single click selects the pad without moving the bone. Press **Escape** or click elsewhere to go back to scrolling the list.

A selected bone's **Reset** restores that bone to its original loaded position; it doesn't reset the whole face. Bone edits can also be undone.

![Expanded jaw bone controls with the movement puck, depth slider, coordinates and Reset](images/bone-controls.png)

When you're happy with the face, it can be saved or exported using the route appropriate to your workspace. The [Getting Started](GETTING-STARTED.md) and [Player Faces](PLAYER-FACES.md) guides cover the next steps.
