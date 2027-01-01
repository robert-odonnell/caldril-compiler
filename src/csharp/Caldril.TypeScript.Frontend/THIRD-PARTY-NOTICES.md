# Third-party notices for Caldril.TypeScript.Frontend

Parts of this project are C# translations of the Go TypeScript compiler in
[microsoft/TypeScript](https://github.com/microsoft/TypeScript), revision
`502a981024b79219b447ed5f376a529df50118e3` (directory `tsc/internal`). Each translated file
starts with a header naming the upstream paths, the functions or types it derives from, and
the statement "Copyright (c) Microsoft Corporation. Licensed under the Apache License,
Version 2.0. Modified: translated to C#." No upstream Go source, test source or baseline is
included in this repository.

Translated so far:

| File | Upstream |
|---|---|
| `Ast/Kind.cs` | `tsc/internal/ast/kind_generated.go` |
| `Ast/NodeFlags.cs`, `Ast/ModifierFlags.cs`, `Ast/SymbolFlags.cs` | `tsc/internal/ast/nodeflags.go`, `modifierflags.go`, `symbolflags.go` |
| `Ast/Node.cs`, `Ast/Symbol.cs` | `tsc/internal/ast/ast.go`, `ast_generated.go`, `symbol.go` |
| `Ast/Utilities.cs`, `Ast/Utilities.Flow.cs`, `Ast/Utilities.Modules.cs` | `tsc/internal/ast/utilities.go`, `ast.go`, `ast_generated.go`; `tsc/internal/core/pattern.go` |
| `Ast/Flow.cs`, `Ast/Node.Flow.cs`, `Ast/Node.Modules.cs` | `tsc/internal/ast/flow.go`, `ast.go`, `ast_generated.go` |
| `Binding/Binder.cs`, `Binding/Binder.Flow.cs`, `Binding/Binder.Modules.cs` | `tsc/internal/binder/binder.go` |
| `Binding/NameResolver.cs` | `tsc/internal/binder/nameresolver.go` |
| `Checking/Types.cs` | `tsc/internal/checker/types.go` |
| `Checking/Mapper.cs` | `tsc/internal/checker/mapper.go` |
| `Checking/Checker.cs`, `Checking/Checker.*.cs` | `tsc/internal/checker/checker.go`, `utilities.go`, `inference.go`, `flow.go` (tables only), `tsc/internal/ast/utilities.go`, `functionflags.go`, `symbol.go` |
| `Checking/Relater.cs`, `Checking/Relater.Worker.cs` | `tsc/internal/checker/relater.go`; the relation helpers of `checker.go`, `utilities.go`, `exports.go` and `printer.go`; `tsc/internal/ast/diagnostic.go` (message chains) |
| `Checking/Diagnostics.Relater.cs` | `tsc/internal/diagnostics/diagnostics_generated.go` (the relater's messages) |
| `Checking/Checker.Flow.cs` | `tsc/internal/checker/flow.go`, `types.go` |
| `Checking/Checker.Narrowing.cs` | `tsc/internal/checker/checker.go`, `utilities.go`; `tsc/internal/ast/utilities.go`; `tsc/internal/diagnostics/diagnostics_generated.go` (the messages used) |
| `Checking/Checker.Iteration.cs` | `tsc/internal/checker/checker.go` (the iteration-types resolver), `flow.go` (includeUndefinedInIndexSignature) |
| `Checking/Checker.Generators.cs` | `tsc/internal/checker/checker.go` (yield expressions and generator types), `utilities.go` (expressionResultIsUnused) |
| `Checking/Checker.Async.cs` | `tsc/internal/checker/checker.go` (awaited and promised types, the async function return rules) |
| `Profile/Relater.Profile.cs` (part), `Profile/Checker.RelationQuestions.cs` (part), `Profiling/ProfileRelationDetector.cs` (part) | `tsc/internal/checker/relater.go` (getVariancesWorker, measured under the profile's relation), `checker.go` (getSignatureApplicabilityError's argument checks, checkTypeArguments, checkClassLikeDeclaration's heritage checks, issueMemberSpecificError); the rest of the files is this project's |
| `Checking/Relater.TemplateLiterals.cs` | `tsc/internal/checker/relater.go` (template literal inference), `utilities.go` (isValidNumberString, isValidBigIntString), `checker.go` (parseBigIntLiteralType) |
| `Checking/TypePrinter.ExpandedParameters.cs` | `tsc/internal/checker/nodebuilderimpl.go` (getExpandedParameters) |
| `Checking/Diagnostics.Iteration.cs` | `tsc/internal/diagnostics/diagnostics_generated.go` (the messages used) |
| `Checking/Diagnostics.Modules.cs` | `tsc/internal/diagnostics/diagnostics_generated.go` (the messages module resolution reports) |
| `Checking/TypePrinter.cs` | `tsc/internal/checker/nodebuilderimpl.go`, `printer.go`; `tsc/internal/printer/printer.go`, `utilities.go`; `tsc/internal/ast/precedence.go` (the type precedences) |
| `Checking/Diagnostics.cs` | `tsc/internal/diagnostics/diagnostics_generated.go` (the messages used) |
| `Checking/JsNumber.cs` | `tsc/internal/jsnum/jsnum.go`, `string.go`, `pseudobigint.go` |
| `Checking/DiagnosticModel.cs` | `tsc/internal/ast/diagnostic.go`; `tsc/internal/diagnostics/diagnostics.go`; `tsc/internal/checker/utilities.go`; `tsc/internal/scanner/scanner.go` (error ranges); `tsc/internal/diagnosticwriter/diagnosticwriter.go` (message flattening) |
| `Checking/Diagnostics.Statements.cs` | `tsc/internal/diagnostics/diagnostics_generated.go` (the messages used) |
| `Checking/CompilerOptions.Checks.cs` | `tsc/internal/core/compileroptions.go`, `options_generated.go` (ScriptTarget) |
| `Checking/Checker.SourceFile.cs`, `Checking/Checker.Statements.cs`, `Checking/Checker.Declarations.cs`, `Checking/Checker.Classes.cs`, `Checking/Checker.TypeNodeChecks.cs` | `tsc/internal/checker/checker.go`, `utilities.go`; `tsc/internal/scanner/utilities.go`, `scanner.go` (TokenToString) |
| `Checking/Checker.ExpressionChecks.cs`, `Checking/Checker.BinaryExpressions.cs`, `Checking/Checker.PropertyAccess.cs`, `Checking/Checker.CallResolution.cs`, `Checking/Checker.NameResolution.cs` | `tsc/internal/checker/checker.go`, `utilities.go`; `tsc/internal/core/core.go` (spelling suggestions) |
| `Checking/GrammarChecks.cs` | `tsc/internal/checker/grammarchecks.go` |
| `Checking/Checker.SymbolDiagnostics.cs`, `Checking/Checker.IndexedAccess.cs` | `tsc/internal/checker/checker.go`, `utilities.go` |
| `Checking/ProgramDiagnostics.cs` | `tsc/internal/compiler/program.go` (bind and check diagnostics, comment directives); `tsc/internal/scanner/scanner.go` (processCommentDirective) |
| `Checking/Checker.PublicApi.cs` | `tsc/internal/checker/services.go`, `exports.go` (the exported wrappers lowering uses), `checker.go` (`isTypeEqualityComparableTo`) |
| `Lowering/CheckerTypes.Expressions.cs` (part) | `tsc/internal/checker/checker.go` (`elaborateError`, `elaborateArrowFunction`, `getBaseTypesIfUnrelated`, `typeCouldHaveTopLevelSingletonTypes`, `isLiteralType`, `isUnitType`, `maybeTypeOfKind`), `relater.go` (`reportRelationError`, part) |

The standard declarations shipped in `typescript/` beside caldril-compile are unmodified declaration
files from `tsc/internal/bundled/libs` at the revision above. They include
`lib.esnext.full.d.ts` and the declarations it references (Copyright (c) Microsoft
Corporation, Apache License 2.0).

`Library/lib.profile.d.ts`, the profile's library declarations, is written for this project, except
its utility type definitions (`Record` to `NonNullable`, under the comment that says so), which are
adapted from upstream's `src/lib/es5.d.ts` (Copyright (c) Microsoft Corporation, Apache License 2.0).

The test project's comparison harnesses also carry headers:
`components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/Binding/ReferenceResolver.cs` translates
`tsc/internal/binder/referenceresolver.go` and parts of `tsc/internal/ast/utilities.go` and `ast.go`;
`components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/Binding/SymbolLocator.cs` translates parts of
`tsc/internal/checker` and `tsc/internal/testutil/tsbaseline`;
`components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/Binding/FlowReachability.cs` translates the
checker's reachability and unreachable-code reporting (`tsc/internal/checker/flow.go`,
`checker.go`); and
`components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/Checking/TypeWriter.cs` translates the type walk of
`tsc/internal/testutil/tsbaseline/type_symbol_baseline.go` and parts of `tsc/internal/ast/utilities.go`; and
`components/caldril-compiler/tests/Caldril.TypeScript.Frontend.Tests/Checking/ErrorBaseline.cs` reads the `.errors.txt` format that
`tsc/internal/testutil/tsbaseline/error_baseline.go` writes (no upstream code is translated there).

## NOTICE

The upstream `NOTICE.txt` begins:

```text
NOTICES AND INFORMATION
Do Not Translate or Localize

This software incorporates material from third parties.
Microsoft makes certain open source code available at https://3rdpartysource.microsoft.com,
or you may send a check or money order for US $5.00, including the product name,
the open source component name, platform, and version number, to:

Source Code Compliance Team
Microsoft Corporation
One Microsoft Way
Redmond, WA 98052
USA

Notwithstanding any other terms, you may reverse engineer this software to the extent
required to debug changes to any libraries licensed under the GNU Lesser General Public License.

```

Its third-party entries (DefinitelyTyped, Unicode, WebGL) cover the library declaration
files and the Unicode data upstream ships. None of that material is translated here, so no
third-party entry pertains to these sources. When a later port translates material they
cover (for example the `.d.ts` library files or the scanner's Unicode tables), the entry
for it is added here.

## Apache License 2.0 (upstream `LICENSE.txt`)

```text
Apache License

Version 2.0, January 2004

http://www.apache.org/licenses/ 

TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION

1. Definitions.

"License" shall mean the terms and conditions for use, reproduction, and distribution as defined by Sections 1 through 9 of this document.

"Licensor" shall mean the copyright owner or entity authorized by the copyright owner that is granting the License.

"Legal Entity" shall mean the union of the acting entity and all other entities that control, are controlled by, or are under common control with that entity. For the purposes of this definition, "control" means (i) the power, direct or indirect, to cause the direction or management of such entity, whether by contract or otherwise, or (ii) ownership of fifty percent (50%) or more of the outstanding shares, or (iii) beneficial ownership of such entity.

"You" (or "Your") shall mean an individual or Legal Entity exercising permissions granted by this License.

"Source" form shall mean the preferred form for making modifications, including but not limited to software source code, documentation source, and configuration files.

"Object" form shall mean any form resulting from mechanical transformation or translation of a Source form, including but not limited to compiled object code, generated documentation, and conversions to other media types.

"Work" shall mean the work of authorship, whether in Source or Object form, made available under the License, as indicated by a copyright notice that is included in or attached to the work (an example is provided in the Appendix below).

"Derivative Works" shall mean any work, whether in Source or Object form, that is based on (or derived from) the Work and for which the editorial revisions, annotations, elaborations, or other modifications represent, as a whole, an original work of authorship. For the purposes of this License, Derivative Works shall not include works that remain separable from, or merely link (or bind by name) to the interfaces of, the Work and Derivative Works thereof.

"Contribution" shall mean any work of authorship, including the original version of the Work and any modifications or additions to that Work or Derivative Works thereof, that is intentionally submitted to Licensor for inclusion in the Work by the copyright owner or by an individual or Legal Entity authorized to submit on behalf of the copyright owner. For the purposes of this definition, "submitted" means any form of electronic, verbal, or written communication sent to the Licensor or its representatives, including but not limited to communication on electronic mailing lists, source code control systems, and issue tracking systems that are managed by, or on behalf of, the Licensor for the purpose of discussing and improving the Work, but excluding communication that is conspicuously marked or otherwise designated in writing by the copyright owner as "Not a Contribution."

"Contributor" shall mean Licensor and any individual or Legal Entity on behalf of whom a Contribution has been received by Licensor and subsequently incorporated within the Work.

2. Grant of Copyright License. Subject to the terms and conditions of this License, each Contributor hereby grants to You a perpetual, worldwide, non-exclusive, no-charge, royalty-free, irrevocable copyright license to reproduce, prepare Derivative Works of, publicly display, publicly perform, sublicense, and distribute the Work and such Derivative Works in Source or Object form.

3. Grant of Patent License. Subject to the terms and conditions of this License, each Contributor hereby grants to You a perpetual, worldwide, non-exclusive, no-charge, royalty-free, irrevocable (except as stated in this section) patent license to make, have made, use, offer to sell, sell, import, and otherwise transfer the Work, where such license applies only to those patent claims licensable by such Contributor that are necessarily infringed by their Contribution(s) alone or by combination of their Contribution(s) with the Work to which such Contribution(s) was submitted. If You institute patent litigation against any entity (including a cross-claim or counterclaim in a lawsuit) alleging that the Work or a Contribution incorporated within the Work constitutes direct or contributory patent infringement, then any patent licenses granted to You under this License for that Work shall terminate as of the date such litigation is filed.

4. Redistribution. You may reproduce and distribute copies of the Work or Derivative Works thereof in any medium, with or without modifications, and in Source or Object form, provided that You meet the following conditions:

You must give any other recipients of the Work or Derivative Works a copy of this License; and

You must cause any modified files to carry prominent notices stating that You changed the files; and

You must retain, in the Source form of any Derivative Works that You distribute, all copyright, patent, trademark, and attribution notices from the Source form of the Work, excluding those notices that do not pertain to any part of the Derivative Works; and

If the Work includes a "NOTICE" text file as part of its distribution, then any Derivative Works that You distribute must include a readable copy of the attribution notices contained within such NOTICE file, excluding those notices that do not pertain to any part of the Derivative Works, in at least one of the following places: within a NOTICE text file distributed as part of the Derivative Works; within the Source form or documentation, if provided along with the Derivative Works; or, within a display generated by the Derivative Works, if and wherever such third-party notices normally appear. The contents of the NOTICE file are for informational purposes only and do not modify the License. You may add Your own attribution notices within Derivative Works that You distribute, alongside or as an addendum to the NOTICE text from the Work, provided that such additional attribution notices cannot be construed as modifying the License. You may add Your own copyright statement to Your modifications and may provide additional or different license terms and conditions for use, reproduction, or distribution of Your modifications, or for any such Derivative Works as a whole, provided Your use, reproduction, and distribution of the Work otherwise complies with the conditions stated in this License.

5. Submission of Contributions. Unless You explicitly state otherwise, any Contribution intentionally submitted for inclusion in the Work by You to the Licensor shall be under the terms and conditions of this License, without any additional terms or conditions. Notwithstanding the above, nothing herein shall supersede or modify the terms of any separate license agreement you may have executed with Licensor regarding such Contributions.

6. Trademarks. This License does not grant permission to use the trade names, trademarks, service marks, or product names of the Licensor, except as required for reasonable and customary use in describing the origin of the Work and reproducing the content of the NOTICE file.

7. Disclaimer of Warranty. Unless required by applicable law or agreed to in writing, Licensor provides the Work (and each Contributor provides its Contributions) on an "AS IS" BASIS, WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied, including, without limitation, any warranties or conditions of TITLE, NON-INFRINGEMENT, MERCHANTABILITY, or FITNESS FOR A PARTICULAR PURPOSE. You are solely responsible for determining the appropriateness of using or redistributing the Work and assume any risks associated with Your exercise of permissions under this License.

8. Limitation of Liability. In no event and under no legal theory, whether in tort (including negligence), contract, or otherwise, unless required by applicable law (such as deliberate and grossly negligent acts) or agreed to in writing, shall any Contributor be liable to You for damages, including any direct, indirect, special, incidental, or consequential damages of any character arising as a result of this License or out of the use or inability to use the Work (including but not limited to damages for loss of goodwill, work stoppage, computer failure or malfunction, or any and all other commercial damages or losses), even if such Contributor has been advised of the possibility of such damages.

9. Accepting Warranty or Additional Liability. While redistributing the Work or Derivative Works thereof, You may choose to offer, and charge a fee for, acceptance of support, warranty, indemnity, or other liability obligations and/or rights consistent with this License. However, in accepting such obligations, You may act only on Your own behalf and on Your sole responsibility, not on behalf of any other Contributor, and only if You agree to indemnify, defend, and hold each Contributor harmless for any liability incurred by, or claims asserted against, such Contributor by reason of your accepting any such warranty or additional liability.

END OF TERMS AND CONDITIONS

```

## V8 and fdlibm

`Checking/EnumPower.cs` translates the VM's copy of V8 13.6.233
`legacy::pow` and the subnormal scaling it uses. The VM copy is in
`components/caldril-vm/third_party/ieee754/ieee754.cc`. The notices below apply to the
translation.

```text
V8 (LICENSE, the terms for the parts of V8 that are not externally maintained
libraries):

Copyright 2014, the V8 project authors. All rights reserved.
Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are
met:

    * Redistributions of source code must retain the above copyright
      notice, this list of conditions and the following disclaimer.
    * Redistributions in binary form must reproduce the above
      copyright notice, this list of conditions and the following
      disclaimer in the documentation and/or other materials provided
      with the distribution.
    * Neither the name of Google Inc. nor the names of its
      contributors may be used to endorse or promote products derived
      from this software without specific prior written permission.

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

fdlibm (LICENSE.fdlibm):

Copyright (C) 1993-2004 by Sun Microsystems, Inc. All rights reserved.

Developed at SunSoft, a Sun Microsystems, Inc. business.
Permission to use, copy, modify, and distribute this
software is freely granted, provided that this notice
is preserved.
```
