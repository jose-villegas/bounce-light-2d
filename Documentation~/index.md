# Bounce Light 2D

| Page | What is in it |
|---|---|
| [Getting started](getting-started.md) | Installing, the four setup steps, what it can't do |
| [Lights](lights.md) | Point lights, beams, flashes, the main light, and when things are drawn |
| [Shaders](shaders.md) | Making your own sprites take the light, and changing how the bounce light falls |
| [How it works](how-it-works.md) | The light field, how a cone travels through the mipmaps, and how to tune the march |
| [Changelog](../CHANGELOG.md) | What changed in each version |

## Running the tests

List the package under `testables` in the project's manifest, and run the edit-mode tests. They draw on the GPU and
read the pictures back, so they are skipped without a graphics device.
