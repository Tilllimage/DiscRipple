# 第三方组件与许可证声明

碟漾 DiscRipple（以下简称“本项目”）使用了以下第三方组件。各组件的版权与许可条件归其作者所有，本项目仅在其许可证允许的范围内使用与再分发。

本项目自身代码采用 [PolyForm Noncommercial License 1.0.0](LICENSE)。该许可证**仅适用于本项目原创代码**，不改变下列第三方组件原有的许可证，也不能限制任何人依据下列许可证使用这些组件。

---

## 1. .NET 8 运行时与 WPF

- 项目：.NET Runtime
- 主页：<https://github.com/dotnet/runtime>
- 项目：Windows Presentation Foundation (WPF)
- 主页：<https://github.com/dotnet/wpf>
- 许可证：MIT
- 版权：Copyright (c) .NET Foundation and Contributors

自包含发布包中包含 .NET 运行时与 WPF 的相关组件。.NET 运行时还包含其他第三方组件，完整声明见：
<https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT>

### MIT License

```text
The MIT License (MIT)

Copyright (c) .NET Foundation and Contributors

All rights reserved.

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

---

## 2. Microsoft Edge WebView2 SDK

- 包：`Microsoft.Web.WebView2` 1.0.2903.40
- 主页：<https://aka.ms/webview>
- NuGet：<https://www.nuget.org/packages/Microsoft.Web.WebView2>
- 许可证：BSD-3-Clause
- 版权：Copyright (C) Microsoft Corporation. All rights reserved.

### BSD 3-Clause License

```text
Copyright (C) Microsoft Corporation. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

   * Redistributions of source code must retain the above copyright
notice, this list of conditions and the following disclaimer.
   * Redistributions in binary form must reproduce the above
copyright notice, this list of conditions and the following disclaimer
in the documentation and/or other materials provided with the
distribution.
   * The name of Microsoft Corporation, or the names of its contributors
may not be used to endorse or promote products derived from this
software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS
"AS IS" AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT
LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR
A PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT
OWNER OR CONTRIBUTORS BE LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL,
SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT
LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE,
DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON ANY
THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

---

## 3. Microsoft Edge WebView2 Runtime

- 名称：Microsoft Edge WebView2 Runtime（Evergreen）
- 说明：运行时由 Microsoft 随 Microsoft Edge 提供，**不属于本项目**，也不包含在本项目的发布包中。
- 使用 WebView2 Runtime 需遵守 Microsoft 的相关许可条款：
  <https://learn.microsoft.com/microsoft-edge/webview2/>

本项目通过 WebView2 SDK 调用系统中已安装的 WebView2 Runtime。本项目的 PolyForm Noncommercial 许可证不适用于 WebView2 Runtime。

---

## 4. 前端

本项目前端使用原生 HTML、CSS 与 JavaScript 实现，**未使用** React、Vue、jQuery 等第三方前端库。

---

## 5. 关于本项目许可证的说明

PolyForm Noncommercial License 1.0.0 是“源码可见（source-available）”许可证，**不是 OSI 认可的开源许可证**。它允许个人、研究、教育及非商业组织等非商业用途，但**禁止商业用途**。

第三方组件（MIT / BSD-3-Clause）仍按各自许可证授权。任何人均可依据这些许可证使用、修改与再分发对应的第三方组件，包括用于商业目的；本项目许可证不对此构成额外限制。
