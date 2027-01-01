# Materials, Textures and Attachments

Skin tone, makeup, markings, eye colour and shine are all controlled by materials. The way they're put together varies between archetypes, so a colour change that works on a human might need a different approach on an alien face.

The basic controls are covered in [Getting Started](GETTING-STARTED.md). This guide goes into the material setups themselves, how textures are chosen, and how hair and accessories fit into the picture.

## Colours, strengths and textures

Most appearance changes involve some combination of these controls:

| Control | What it does |
| --- | --- |
| Colour | Usually sets a tint, such as skin or lipstick colour. Some colour-style controls select texture channels or regions instead. |
| Strength or blend | Controls how strongly an effect is applied or mixed with another layer. A colour may be barely visible if its strength is low. |
| Texture | Supplies surface detail, a pattern or a mask defining where an effect appears. |

If a new colour appears to do absolutely nothing, its strength and mask are worth checking before the colour picker is blamed. Different faces and games expose different settings; the controls shown are those supported by the current material.

### The colour picker

The picker is opened with **Edit** beside a colour swatch. A colour can be selected with the wheel, adjusted with **BRIGHTNESS** and **HDR Intensity**, or entered through the RGB and HEX fields. **Apply** keeps the change and **Cancel** restores the previous value.

HDR intensity allows colours brighter than the normal display range, which can have a strong effect on highlights or glow. HEX is useful for ordinary colours, but doesn't represent the full HDR value. The **A** channel also has different jobs in different parameters; it shouldn't automatically be treated as transparency.

Try a couple of the lighting presets on the left of the preview before settling on a colour. Something that looks quite subtle under **Studio** can be a bit of a surprise under **Cinematic** or **Warm Interior**.

![Iris colour picker with the wheel, brightness, HDR intensity, RGBA and HEX controls](images/colour-picker.png)

## How the archetypes work

### Human Male and Female

**Skin Tone** is the starting point for overall skin colour. **Skin Light Scattering**, transmission and specular controls affect its response to light, so those can be adjusted separately once the base colour looks right.

The **Face Diffuse Texture** supplies the underlying appearance. **Face Normal Texture**, secondary normals and **Normal Blend** affect the surface detail seen under lighting. Skin tone alone won't replace the features painted into those textures.

On Human Female materials, makeup colours are paired with controls such as **Eyeshadow Strength**, **Eyeliner Strength**, **Lipstick Strength** and **Blush Strength**. Their placement is defined by the **Makeup Mask Texture**. For a different lipstick look, for example, the lip tint colour and lipstick strength can be adjusted first; a different makeup mask is needed if the placement itself should change - and the vanilla game only includes one.

Brows, beards and other facial additions have their own colours, strengths and textures. The exact controls vary between games and between Player and NPC materials. On human NPCs, the brows and beard are combined into a single texture. On Player heads they're applied separately, with their own settings.

**Brow Texture** is a Player material option. If you're editing a human NPC and want to change their eyebrows, bear in mind that swapping the combined texture can change their facial hair as well.

**Iris Colour**, **Sclera Colour** and **Eyelash Colour / Opacity** are separate from the skin and makeup. Hair colour is separate again, with the scalp pairing covered under [Hair and accessories](#hair-and-accessories).

**A word of warning about glowing eyes.** In LE2 and LE3, Shepard's eye textures tell the game which bits should glow as the Renegade scars get worse. An ordinary NPC eye texture can make the *entire* eye glow red. If you just want a different eye colour, start with **Iris Colour**.

The [Renegade scars preview](PLAYER-FACES.md#preview-renegade-scars) temporarily uses the game's eye and scar textures. Moving the slider won't replace the textures you've chosen for your headmorph.

### Asari

Asari share an eye material with Human Female, so the same settings will apply to both. Alongside the main skin colour, **Secondary Skin Colour** can be mixed in with **Secondary Skin Blend**. Complexion, makeup and tattoos are grouped under **Markings**.

**Makeup Texture** defines the makeup placement, with **Eyeshadow Colour**, **Lipstick Colour**, **Makeup Strength** and **Makeup Region** controlling the result. The tattoo layers use the pattern and region controls described below.

### Salarian

**Skin Tone**, **Secondary Skin Colour** and **Secondary Skin Blend** control the base colours. Extra complexion detail can be changed with **Complexion Texture**, **Complexion Colour**, **Complexion Strength** and its mask controls.

The **Surface Tint Mask** and **Complexion and Tattoo Mask** define the areas those effects can use. For markings, the texture, selected region and tint all need to work together. **Iris Colour**, **Pupil Colour** and **Eye Emissive Strength** are available for the eyes.

### Turian

The main skin colour and secondary skin blend are joined by **Bone Plate Tint** and **Eye Socket Tint**. Complexion settings and the two tattoo layers are found under **Markings**. Male and Female Turians (the latter of which is used by Diversification Project) use the same material-control layout.

The **Face Region Mask** defines regions around the brows/forehead, middle face and jaw/mandibles. **Surface Tint Mask** is involved in the skin, teeth and eye-socket colour regions. If only part of a colour change is showing, the selected region and mask are worth checking.

### Tattoo/Complexion layers on Alien Faces

Asari, Salarians and Turians have two tattoo layers as well as a complexion. You can give each tattoo its own pattern and choose where it appears on the face. Both layers share the same **Tattoo Colour**.

1. The **Tattoo Texture** (**Tattoo Pattern Texture** on Salarians) is chosen for the pattern options it contains.
2. Use **Tattoo 1 Pattern Channels** to pick a pattern. For example, pure green selects the green channel of the texture. White uses all three channels.
3. Use **Tattoo 1 Region Channels** to choose where the pattern appears. On an Asari, for example, try pure red for the upper face, then pure green for the inner cheeks, chin and jaw. Use **Tattoo 1 Region Alpha** for the areas in the last column of the table below.
4. Choose the actual tint with **Tattoo Colour**.
5. The second layer can then be set up through the corresponding **Tattoo 2** controls. This allows you to combine two different tattoos for different sections of the face in creative ways - but they always share the same colour.
6. The complexion uses the same regions, but has its own **Complexion Colour**.

So if you want a blue tattoo on an Asari's chin, you can quite happily have a red pattern selector, a green region selector and a blue tattoo colour. The table below should save you a bit of trial and error.

**Region Channel Tips**

| Archetype | Red | Green | Blue | Alpha |
| --- | --- | --- | --- | --- |
| Asari | Upper Face | Inner Cheeks / Chin / Jaw | Forehead / Scalp / Outer Cheeks / Neck | Sides & Back of the Neck |
| Salarian | Eyes / Brow / Cranium | Under Eyes / Cheeks | Mouth / Chin / Neck | Back of the Neck & Head |
| Turian | Brows / Forehead | Cheeks / Nose | Jaw / Mandibles | Head Spikes |
| Krogan (Complexion Only) | Eyes / Brows / Nose | Cheeks / Mouth / Chin | Neck | — |
| Batarian (Complexion Only) | Brows / Forehead | Chin / Neck | Cranium / Back of the Head | — |

Vorcha have a single tattoo layer and don't use a region mask for it.

For a look at both layers working together, open `sta20_asari_councilor` in **LE1 GlobalMorphs.pcc** and go to **Features → Markings**. The Asari Councillor uses the red channel for her first pattern and the green channel for her second. Both use the same purple **Tattoo Colour**. Try changing it and watch the markings on her forehead and chin change together.

![The LE1 Asari Councillor with her original face markings and both sets of tattoo controls visible under Markings](images/asari-tattoo-channels.png)

### Krogan

Regional colours are controlled with paired colour and strength settings: **Face Gradient** under **Head**, **Head Plate Gradient** under **Facial Structure → Head Plates**, and **Lip Gradient** under **Mouth / Jaw**. The **Gradient Selector** texture controls their affected areas.

A colour and its corresponding strength should be adjusted together when changing a gradient. **Wrex Spec Strength** is intended for Wrex's unique specular texture, so it isn't a general-purpose shine control for every Krogan.

### Batarian

**Regional Colour** under **Facial Structure** contains paired **Face**, **Neck** and **Top Head Gradient** colours and strengths. The **Gradient Selector** texture determines where those colours are applied.

A new gradient colour won't change a region that's excluded by its selector texture.

### Vorcha

**Muzzle Colour**, **Secondary Muzzle Colour** and **Teeth / Bone Colour** control different parts of the head. Their areas are defined by the **Region Mask**.

**Iris Colour** and, where available, **Eye Glow Colour / Intensity** control the eyes. Vorcha appearance changes are handled through these material controls; morph sliders aren't available.

## Choosing textures

The texture's role matters as much as its name:

| Texture type | What to expect |
| --- | --- |
| Diffuse | The main surface colours and painted detail. |
| Normal / Complexion / Addition | Surface detail that reacts to light, without changing the mesh's shape. |
| Specular | The strength or character of reflections and highlights. |
| Mask / Tint | Regions or channels used by colours, patterns and other effects. These can look quite odd as ordinary images. |

Some textures pack several kinds of information into different channels. A diffuse, normal and mask from unrelated setups may therefore produce a very different result from the one expected. Texture randomisation uses eligible paired families; manually choosing a texture shouldn't be assumed to replace all of its partners too. I highly recommend relying on Randomisation unless you're very familiar with what these textures do and how to find them.

### Using the texture picker

The dropdown can be searched by texture name, full path, source package or origin. Thumbnails are shown in the list, with a larger preview and source information on hover.

Hover over a choice to preview it on the face. Click or press **Enter** to keep it, or press **Escape** to cancel. Drag the little handle at the top of the list upwards to see more rows. If the texture names are getting cut off, widen the Face Editor pane.

The **Show all physical sources** checkbox reveals the available instances of a texture's path, including installed, manually added and open-package sources. It's useful when the same texture exists in several places, such as a vanilla copy and a modded one.

Supported texture replacements declared by an installed mod's `.m3to` file can also appear beside the stock texture in the normal list. Check the source package before choosing one. If an installed override isn't showing, use **Rescan Mods** in Mesh/Texture Databases. Randomisation doesn't automatically choose these mod replacements.

You'll usually see fewer choices for Shepard than for an NPC. The game needs to be able to load Shepard's face wherever you take them. A texture that's only available during one particular mission isn't much use when you're back on the Normandy.

For mod developers, that means the texture needs to be available at the same object path in a seekfree BIOG package, a startup package or the game's Player morph factory. A copy in a level PCC is fine if the game can also find it at that path in one of those packages. This is why the same database can offer different choices for Shepard and an NPC.

![Texture picker with search, thumbnails, source information and Show all physical sources](images/texture-picker.png)

### Adding a missing texture or mesh

Installed mods can be refreshed through **Mesh/Texture Databases → Rescan Mods**. A specific asset can also be added manually:

1. Open **Mesh/Texture Databases**, then **Add Custom Asset** beside the relevant game.
2. Choose the PCC containing the asset you want.
3. Tick the **Texture2D** and/or **SkeletalMesh** entries you wish to add to the database.
4. **Confirm** the selection.

Loose DDS or PNG files can't be added here. The texture needs to be a Texture2D in a PCC first. **Add Custom Asset** tells MFE where to find it. It doesn't change when the game loads that package, so the same restrictions still apply to Player faces.

## Hair and accessories

Open **Features → Hair / Accessory Meshes** and choose **Hair Mesh** or **Other Mesh**. Search by name, path or source package and hover over a choice to preview it. Click or press **Enter** to keep it, or press **Escape** to cancel. **None** removes the attachment from that slot.

The **Hair / Accessory** checkbox above the preview only shows or hides the attachment there. It doesn't remove the selected hair from the saved face.

### Hair and scalp matching

The visible hair mesh and the scalp texture aren't always independent. Some styles (such as Braids or Mohawk) are intended to be used with particular scalp textures, so MFE may offer **Match Scalp Textures** when the hair is changed.

**Yes** applies the matching textures, and sometimes switches the head to use the Player scalp material if needed. **No** keeps the current scalp setup. The prompt is only shown where a pairing is available; every hairstyle isn't automatically given a new scalp.

**Hair Colour** changes the tint, while scalp controls affect the part drawn onto the head. A mismatch can leave a painted hairline or scalp detail showing beneath a new style.

For human faces, the **Hair** category brings together available hair shape controls, hair colour, highlights and supported hair texture controls. Hair Colour is shared with the scalp, so it can affect both the mesh and the hair drawn onto the head. Where the selected hair material supports an explicit diffuse texture, that can be chosen here too. Other unsupported hair maps remain inherited from the hair material.

Choosing a different hair mesh clears the previous hair diffuse override so the new style can use its own texture. This is part of the same change: one **Undo** restores both the previous hair and its diffuse choice.

### Saving attachments

For NPCs, hair and accessory changes are applied to the actor through **Assign Materials to Actor**, then the PCC is saved. Existing components are updated; new hair/accessory mesh components aren't created. The steps are covered in [NPC Faces and Actor Assignment](NPC-FACES.md).

In a [Custom Mesh Workspace](CUSTOM-MESHES.md), attachments are preview only and aren't included in the mesh PCC export. An MFE material RON can retain references for preview.

## Reuse a material setup

For a compatible face in the same game and archetype, **Copy Material Data** and **Paste Material Data** are available in the face's right-click menu. They transfer material values and textures, with the destination's attachment selections kept.

**Export Materials** saves an MFE material RON for later use, and **Import Materials** applies one to a compatible face. These presets can also include hair/accessory references where supported, so the result should be checked after import. In a Custom Mesh Workspace, the slot assignments are kept and only settings supported by the assigned materials are applied.

Human material settings can also be transferred through **Import TSE RON** and **Export TSE RON**. These actions handle material data; a full exported headmorph is brought in through **Import Morph Face** instead. Opening a TSE material preset with empty mesh LODs from an empty workspace loads a generic head to preview the materials. Choose the intended game and gender if prompted.

Material changes still need to be saved through the relevant workflow: directly into a [Player save](PLAYER-FACES.md), applied to the [NPC actor](NPC-FACES.md) and saved, or exported from the [Custom Mesh Workspace](CUSTOM-MESHES.md).

[Back to the documentation](../README.md#documentation)
