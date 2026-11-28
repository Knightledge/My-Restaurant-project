Japanese Izakaya - Low Poly 3D Asset Pack
Version 1.2
by YumeForge - https://yumeforge.itch.io/

Free sample of the Japanese Izakaya low-poly asset pack: a few assets to try
the style, in FBX, glTF and OBJ with the colour atlas.


FORMATS AND TEXTURE
-------------------
- One file per asset in each format; file names are the asset names.
- One material, "MasterAtlas", using one colour atlas: MasterAtlas-Colour.png,
  2048 x 2048 PNG. No normal, roughness or emission maps.
- Scale: 1 unit = 1 metre. Each asset's pivot sits at the file origin (0, 0, 0).
- Some assets are made of several parts grouped under one parent object (for
  example doors, lids and switches that can be moved, or containers with liquid surface). 
  Select the parent to move the whole asset, or select a child part to adjust it.
- FBX: exported for Unity (-Z forward, Y up, transform applied). Textures are not
  embedded; keep MasterAtlas-Colour.png in the same folder as the .fbx files.
- glTF: .gltf + .bin, texture path "Textures/MasterAtlas-Colour.png".
- OBJ: each .obj has its own .mtl, which points at MasterAtlas-Colour.png in the same folder.
  OBJ has no hierarchy, so assets made of several parts arrive as separate objects.
- Tested in: Unity 6000.3.14f1 and Godot 4.6


CHANGES IN 1.2
--------------
- New assets in the full pack: FireExtinguisher, TrashBin, WallKitchenL_Shelf (77 -> 80 assets).
- Improved topology on 31 existing assets of the full pack. They look mostly the same as before.
- Origins are now centred: every asset sits at the file origin (0, 0, 0).
  Updating from 1.1? Objects already placed in your scenes may shift when you
  swap in the new files, so check their positions.
- Colour atlas updated (MasterAtlas-Colour.png, still 2048 x 2048).
- Formats: FBX, glTF and OBJ.


LICENSE
-------
✓ Personal and commercial use
✓ Royalty-free
✓ Modify for your project
✗ Do not resell or redistribute raw assets
✗ Do not include in other asset packs


CREDITS
-------
3D models and texture: YumeForge.


CONTACT
-------
Questions or requests: comment on the itch page or email yumeforgesapporo@gmail.com
If you enjoy the pack, a rating really helps.
