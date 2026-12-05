# Unimator Release Notes

## 0.9.6

### Added

- Added the retained UI animation host with GPU-backed Dope Sheet and Curve Editor rendering
- Added the Chain IK scene tool with FABRIK posing, pole-vector support, and constraint transfer workflows
- Added the Dependency constraint for learned source-to-target transform relationships
- Added Curve Easing and Timing Curve authoring windows
- Added Smart Clear key reduction and validation
- Added Snap to Frames for selected curve keys
- Added global-pose copy and paste tools and record-mode pose mirroring
- Added Onion Skin visualization and multi-object trajectory display for locked objects
- Added timeline range notes, ruler context actions, and Alt-drag clip-length editing
- Added the Unimator Audio timeline, runtime playback component, baking, inline waveforms, and adjustable track height
- Added destructive audio clip editing with selection, gain, fades, cut, copy, paste, delete, Undo/Redo, Save, and Save As
- Added a contextual Help panel with user-triggered online video help
- Added Animation Hierarchy search, property add/remove actions, sibling reordering, editable paths, and hidden-property grouping
- Added the `Focused` playback-follow mode to keep the playhead centered while preserving timeline zoom
- Added animation-state tinting to the Transform Inspector during Preview and Record

### Improved

- Migrated Animation Context and Constraint Manager workflows to retained UI presentation
- Improved Animation Context drag-and-drop, per-track state restoration, background preview, and active-list refresh behavior
- Improved Curve Editor and Dope Sheet playback performance, dense-key rendering, selection handling, and viewport limits
- Improved Curve Editor live feedback while moving or scaling keys and dragging tangents
- Improved Unimator Audio waveform accuracy, theme integration, gain controls, clip switching, and long-clip responsiveness
- Improved Parent Child, Multi Referential Parent, Chain IK, Path, Spine, and Physics constraint authoring and preview behavior
- Improved Constraint Manager ordering, colors, creation flows, gizmos, and missing-script repair for Physics constraints
- Improved frame navigation, timeline focus behavior, ruler masking, and minimum zoom handling
- Improved Unity 6000.0 through 6000.5 compatibility through version-specific public API adapters

### Fixed

- Fixed Offset mode corrupting or progressively re-offsetting curve keys
- Fixed Curve Editor key ghosting and incorrect yellow-arrow value labels during retained selection transforms
- Fixed key snapping, rectangle selection, tangent actions, interpolation rendering, and context-menu regressions
- Fixed missing Frame Selected and Frame All controls and incorrect Dope Sheet pixel snapping
- Fixed Audio gain text entry and restored predictable absolute dB behavior
- Fixed Path and Spine constraint setup-pose, target, and animation-preview regressions
- Fixed missing Physics constraint references not being restored by the repair command
- Fixed Animation Context reopening without refreshing its visible clip list
- Fixed seven Unity 6000.5 serialization analyzer warnings without changing persisted user state

### Asset Store compliance

- Replaced the legacy IMGUI animation host with the retained UI implementation
- Removed Unity Reference-Only production sources and legacy duplicate implementations
- Removed dependencies on non-public Unity Editor APIs
- Moved shipped code into publisher-owned assemblies and namespaces
- Restricted package output to the `Assets/Plugins/Unimator` root with explicit documentation and third-party notices

## Compatibility notes

- Import the package revision built for the current supported Unity editor line
- Do not combine editor DLLs from different Unimator releases or Unity versions
- Back up production projects before updating
- Existing rigs that use Chain IK pole vectors may produce a different pose after updating because the pole-vector calculation is now active
- Contextual video help requires network access to Yandex Disk; the animation tools remain usable when the video service is unavailable
- Opening destructive Edit Clip mode for very long compressed audio can still require a full PCM decode and may temporarily stall the Editor

See `README.md` for installation, updating, removal, and support information
