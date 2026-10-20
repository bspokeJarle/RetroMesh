# RetroMesh Direct3D 11 Renderer

This Windows renderer draws projected triangles from `RetroMesh.Engine` using Direct3D 11.
The NuGet package depends on the matching `RetroMesh.Engine` version.

The HLSL shader is embedded in the assembly, so a game can run without copying shader
files from the RetroMesh source tree. For local shader experiments, place
`Shaders/ProjectedTriangle.hlsl` beside the executable; that file overrides the
embedded shader.

RetroMesh is released under the MIT License.
