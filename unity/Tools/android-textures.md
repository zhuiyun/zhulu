# Android model texture packaging

The Android workflow first syncs and verifies the authored assets, then creates
an isolated project at `build/AndroidProject`. The original GLBs and their source
hashes are never edited. Local staging uses:

```sh
python3 -m unittest discover -s unity/Tests -p 'test_android_textures.py' -v
python3 unity/Tools/prepare_android_textures.py --source unity --output build/AndroidProject
```

Use a new output directory on each run. Only `Assets`, `Packages` and
`ProjectSettings` are copied; Unity Library/build caches are not source assets.
Run `Zhulu.Editor.ZhuluArtSetupMenu.BuildAndroidCI` in the staged project with
the Android target. Normal editor scene generation in `unity` remains supported.

The staging script externalizes GLB PNG/JPEG textures and shares identical bytes
only when their color-space role and sampler settings also match. A texture used
as both color and data gets separate bindings. All material factors, alpha mode,
UV transforms, geometry buffers, skeletons and animation data are retained. The
binary chunks are checked byte for byte; image bytes are copied without resizing
or JPEG re-encoding. Images outside Assets and unknown material/texture extension
layouts fail explicitly.

`MobileModelTextures` applies ASTC 6x6 to model color/data maps and ASTC 4x4 to
normal maps and nearest-filtered artwork. Raw glTF normals stay linear RGB;
Unity normal-map channel repacking is deliberately disabled. Source dimensions
are retained. UI art, font coverage, flag glTFs and map streaming are unchanged.
On `qa/zhulu-macos`, the playable APK contains only ARM64 libraries. The
separate emulator probe uses x86_64. The workflow checks the native libraries
inside each QA APK before upload. The standard Android CI target still supports
both architectures.

Before building, textures are imported before GLBs. Validation rejects missing
prefabs, embedded texture subassets, unexpected formats/color spaces or reduced
dimensions. The build log reports ASTC storage including mipmaps separately
from the actual APK file size. These quantities are not interchangeable.

The workflow uploads the conversion manifest as `zhulu-android-texture-audit`.
Compare APK size with a build using the same architectures; the older ARM64-only
APK is not a clean baseline for the current universal APK. On-device visual QA
must check close-up buildings, skin/armor shading, transparent foliage and
sampler edges. ASTC support and fallback memory use must be checked on target
devices; this first pass does not claim lossless GPU compression.
