# Third-party notices

FreeFill is MIT licensed — see [LICENSE](LICENSE). Built releases contain `FreeFill.dll` (with the IMT decal AssetBundle embedded) and `CitiesHarmony.API.dll`. The MIT notices for those redistributed components are reproduced below. Build-time and optional integrations are listed at the end; none of their code or binaries are shipped.

## Intersection Marking Tool / NodeMarkup (git submodule `externals/NodeMarkup`)

The decal shader, mesh and materials in `FreeFill.dll` are the `imt-win` AssetBundle from this project. Submodule pinned at `cbc3ec2` (v1.15). https://github.com/MacSergey/NodeMarkup

The rendering of network decorations (`Data/Decorations.cs`: which networks are accepted, the left and right control matrices, the mesh scale, the surface and height maps and the combined LOD batches) follows `NetworkRender.cs` and the network line style of this project.

MIT License

Copyright (c) 2020 MacSergey

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

## CitiesHarmony (git submodule `externals/CitiesHarmony`)

`CitiesHarmony.API.dll` ships with the mod; the binary comes from the `CitiesHarmony.API` 2.2.0 NuGet package (MIT). The submodule is pinned at `b3df328` (v2.2.2 + 3 commits) and is not itself shipped. The Harmony runtime is provided by the separately installed CitiesHarmony mod. https://github.com/boformer/CitiesHarmony

MIT License

Copyright (c) 2017 Felix Schmidt

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

The NuGet package metadata also lists `Copyright 2020 boformer` (the same author) with an MIT license expression.

## Build-time and optional components (not redistributed)

- `Microsoft.NETFramework.ReferenceAssemblies` 1.0.3 — MIT, Microsoft. Build-only reference assemblies; not included in releases.
- [UnifiedUI](https://github.com/kianzarrin/UnifiedUI) — optional toolbar integration detected by reflection; MIT License, Copyright (c) 2022 UnifiedUI. Its DLL is not shipped.
- 81 Tiles 2 (EightyOne2) — MIT License, Copyright (c) 2022-26 algernon (K. Algernon A. Sheppard). When it is installed, FreeFill reads its "build outside of owned tiles" setting (`EightyOne2.Patches.GameAreaManagerPatches.CrossTheLine`) by reflection. No code or assets of it are shipped; the licence text is reproduced below as a courtesy.
- Network Anarchy — MIT License, Copyright (c) 2022 Quboid. When it is installed, FreeFill reads its Anarchy switch (`NetworkAnarchy.NetworkAnarchy.Anarchy`) by reflection. No code or assets of it are shipped; the licence text is reproduced below as a courtesy.

### 81 Tiles 2 licence

MIT License

Copyright (c) 2022-26 algernon (K. Algernon A. Sheppard).

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

### Network Anarchy licence

MIT License

Copyright (c) 2022 Quboid

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
