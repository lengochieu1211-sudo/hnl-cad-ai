# HNL CAD Pro Mobile · TEST
Isolated Android/Web project migrated from HNL CAD Pro v1.7.0; desktop HNL CAD AI is unchanged. This research branch contains only source, included UI assets, explicitly synthetic tests, and a no-deploy verification workflow.

## Build
- Node 22, Android SDK 35, Build Tools 35.0.0, JDK 17, and Gradle 8.9.
- In `web`: `npm ci`, `npm run build`. Build stages the matching Web IFC WASM from the locked npm dependency.
- Copy `web/dist/.` to `android/app/src/main/assets/web/`, then `gradle -p android :app:assembleDebug`.
- Test package is `com.cadfast.pro.test`, independently installable. No release keystore or release signing configuration is present. The workflow does not publish a release or upload public APK artifacts.
- CAD fixture: from `web`, bundle `tests/nested-attrib.test.ts` with esbuild and run the bundle in Node.

## Evidence and limits
The targeted DXF fixture exercises nested attribute position, layer-0/BYBLOCK, truecolor, visibility, and SVG output for already-evaluated anonymous geometry. This is not a claim of arbitrary DWG/Dynamic Block feature parity. Not all files conform to the same AutoCAD/Office/PDF features; use supported synthetic fixtures and inspect unsupported cases separately.

The bundled font files identify as DejaVu Sans and DejaVu Serif; see `licenses/DejaVu-notice.txt`. Third-party package versions and their terms remain with their upstream projects; see `web/package-lock.json`. This branch does not choose a new license for the user's application code.

