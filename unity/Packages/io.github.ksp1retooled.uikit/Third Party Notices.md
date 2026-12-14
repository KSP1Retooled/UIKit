# Third Party Notices

This package contains third-party software under the following licences.

## AssetsTools.NET

`Editor/Plugins/AssetsTools.NET.dll` is from
[AssetsTools.NET](https://github.com/nesrak1/AssetsTools.NET) 3.0.5.

```
MIT License

Copyright (c) 2020 nesrak1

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
```

## TextMesh Pro

The `TextMeshPro` folder is TextMesh Pro 1.2.2, from the
`com.unity.textmeshpro` package. KSP has the same version. UIKit made these
changes:

- The assemblies are named `UIKit.TextMeshPro` and `UIKit.TextMeshPro.Editor`.
- The editor scripts look for their resources in this folder.
- `TMP_UpdateManager` no longer subscribes to
  `RenderPipeline.beginFrameRendering`, which Unity 2019 removed.
- The tests, documentation and Examples & Extras package were left out. The
  menu item and the importer button for Examples & Extras were removed.

`Imports/sharedassets0.assets/NotoSans-Regular SDF.asset` is a copy of
TextMesh Pro's `LiberationSans SDF` font asset, from TMP Essential Resources,
with its objects renamed. Liberation Sans is under the
[SIL Open Font License 1.1](https://openfontlicense.org).

TextMesh Pro is under the Unity Companion License, in
`TextMeshPro/LICENSE.md`:

```
TextMesh Pro copyright © 2014-2018 Unity Technologies ApS

Licensed under the Unity Companion License for Unity-dependent projects--see [Unity Companion License](http://www.unity3d.com/legal/licenses/Unity_Companion_License).

Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions.
```
