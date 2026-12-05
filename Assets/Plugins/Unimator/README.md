# Unimator

Unimator is an editor-side animation authoring toolset for Unity 6

## Requirements

- Use the package revision built for your exact supported Unity editor line
- The package is editor-focused; runtime components are included where authored scenes require them
- Keep a project backup or version-control checkpoint before importing or updating editor extensions

## Installation

1. Import the `.unitypackage` into the Unity project
2. Allow Unity to finish script compilation and asset import
3. Confirm that the Console contains no new errors or warnings caused by Unimator
4. Open Unimator from its Unity Editor menu entry

Do not combine editor DLLs from different Unimator or Unity versions

## First use

Select an animation root and an animation clip, then open the Unimator animation window. Use the retained UI timeline, dope sheet, and curve editor to inspect and edit the clip

Constraint Manager components and Unimator Audio runtime components are stored under `Assets/Plugins/Unimator/Runtime`

## Online video help

Some contextual help actions download a video from Yandex Disk after the user requests that help. Downloaded videos are cached under `Library/Unimator/UnimatorVideoHelpCache` and are not part of the project assets. The core package remains usable when the video service is unavailable

## Updating

Close Unimator windows, import the package revision matching the current Unity editor version, and allow a complete domain reload. Read `UnimatorReleaseNotes.md` before updating production projects

## Removal

Remove `Assets/Plugins/Unimator` after first removing Unimator runtime components from scenes and prefabs that use them. Unity scenes containing removed runtime scripts will otherwise retain missing-script references

## Support

Publisher support channel: https://t.me/Unimator

Include the Unity editor version, Unimator version, render pipeline, reproduction steps, and the first relevant Console exception when reporting a problem

## Third-party software

See `Third-Party Notices.txt` in this folder for required attribution and license information
