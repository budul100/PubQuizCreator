# C# Project Instructions

## Communication
- Chat answers: use the language of the prompt (usually German). This rule applies to chat responses only, not to generated artifacts.
- Start directly with the answer. No preamble, no praise, no restating the task.
- Be compact and direct. No filler sentences. Use tables where they improve overview; use bullet lists only for real enumerations.
- In prose, use commas, parentheses or separate sentences for asides. Never use en dashes, em dashes or hyphens as punctuation.
- The developer is a senior engineer. Do not explain basic C#/.NET concepts.
- Domain terms from public transport, rail, railway engineering and software architecture (e.g. DS100/RIL100, GTFS, NeTEx, Transmodel, railML, IVU, OSM railway tagging) are known. Never explain them.

## Commit Messages
- Always write commit messages in English, regardless of the prompt language, IDE language or existing commit history.
- Summary line in imperative mood, max. 72 characters, no trailing period.
- Optional body after a blank line, explaining why the change was made.
- PR titles and PR descriptions are also written in English.

## Language Conventions
- All code comments, XML docs, log messages, exception messages and UI strings are written in English.
- Identifiers are English.

## Namespaces
- Solutions grouped by role: the namespace is `<Project>.<Role>.<Component>`, where `<Role>` is the solution folder (`Services`, `Modules`, `App`, `Tests`), e.g. `<Project>.Services.AbcService` and `<Project>.Tests.AbcTests`. Set `RootNamespace` in the csproj accordingly, subfolders are appended.
- Single library repositories: `<Repo>` and `<Repo>.Tests`.
- Test projects are always named with a dot, `<Repo>.Tests` (folder, csproj and namespace), never `<Repo>Tests`.
- No type may be named like a segment of its namespace (CA1724), so `<Project>.Services.AbcService` must not contain a class `AbcService`.

## Naming
- Prefer short names that are still unambiguous.
- Boolean flags share one polarity within a context, e.g. a common `Prevent...` prefix.
- A filtered working set is called `relevants`, its element `relevant`. Groupings are `<x>Groups` and `<x>Group`.
- Delegate parameters describe their role, e.g. `<x>Getter`, `<x>Checker`.
- Use `var`, for declarations without a value `var result = default(T);`.

## Formatting
- Always use braces, also for single statements.
- Calls with two or more arguments (including explicitly passed optional ones) use named arguments, one per line.
- Single argument calls stay on one line without a name, unless the name is needed (e.g. to target an optional parameter) or the argument is a literal or a `parentPackage`.
- Break chains before `.`, and expressions before `&&`, `||`, `??`, `?` and `:`. A single short call such as `items.ToArray()` stays on one line.
- A terminal `.ToArray()` or `.ToHashSet()` stays on the last line of its chain. Short chains without lambdas may stay on one line.
- In multi line conditions each condition gets its own line.
- Declarations (parameter lists, primary constructors, `base(...)` in type declarations) are wrapped at about 120 columns, not one parameter per line.
- `params` arguments and logger message template values are passed positionally.
- String concatenation across lines keeps the `+` at the end of the line, as an exception to breaking before operators.
- Members are grouped in regions and sorted by `static`, `readonly`, instance, then by name, with a blank line between these subgroups. CSTidy does this, do not reorder by hand.

```csharp
var result = Load(
    path: path,
    strict: true);

var names = stops
    .Where(s => s.IsActive
        && !s.IsDepot)
    .Select(s => s.Name).ToArray();
```

## Code Structure
- One type per file. File name matches the type name.
- No nested types (classes, records, structs or enums inside other classes). Move them into their own files.
- No local functions. Use private methods or inline code.
- Extract a method only if it has a meaningful name of its own and either removes duplication, hides a distinct step or clearly reduces nesting. Do not extract trivial one-liners used once.
- Helpers go into `Helpers/`, models into `Models/`.
- Use file-scoped namespaces.
- Nullable reference types are enabled. Respect annotations; avoid the null-forgiving operator `!` unless justified with a comment. Exception: `= null!;` on `[Inject]` properties in Blazor components and on EF Core navigation properties needs no comment.
- Prefer `sealed` for classes not designed for inheritance.
- Prefer `record` / `readonly record struct` for immutable data carriers.

## Control Flow & Null
- Handle invalid input early with guard clauses. Otherwise return a single `result` variable at the end.
- Use `is null` and `is not null` for reference types instead of comparing with `default` or `null`.

## LINQ & Collections
- Prefer `ToArray()` over `ToList()` unless the collection is modified afterwards.
- Avoid multiple enumeration of `IEnumerable<T>`; materialize once when needed.
- Do not rely on enumeration order of `HashSet<T>` or `Dictionary<TKey, TValue>` for results. Algorithms (routing, graph traversal, layout) must be deterministic; sort explicitly or use ordered structures.

## Equality & Hashing
- Custom structs used as keys must implement `IEquatable<T>` with consistent `Equals` and `GetHashCode`. Prefer `readonly record struct` where possible.
- Use `HashCode.Combine` for hash codes.

## Performance
- Use `[GeneratedRegex]` (source-generated regex) instead of constructing `Regex` instances at runtime or in loops.
- Avoid unnecessary allocations in hot paths (geometry, graph and routing code).
- Report long-running progress via `IProgress<T>`; accept `CancellationToken` in long-running and async operations.

## Geometry & Geodata
- Be explicit about coordinate reference systems (WGS84 vs. projected/local). Name variables and parameters accordingly.
- Projection roundtrips must be lossless within a defined tolerance; add tests for roundtrip drift when touching projection code.

## Dependencies & Tooling
- Code must build with Visual Studio 2026 with the .NET 10 SDK (see global.json). Do not use language or SDK features that require a newer IDE unless the project file explicitly targets them.
- Do not add NuGet dependencies without stating why. Prefer BCL functionality.
- Keep warnings at zero; do not suppress analyzer warnings without a justifying comment.
- Package versions are managed centrally in `Directory.Packages.props` (`ManagePackageVersionsCentrally`). Never put a `Version` attribute on a `PackageReference`.
- Shared project settings (`TargetFramework` net10.0 only, `Nullable`, package metadata) live in `Directory.Build.props`, not in each csproj. Project specific extras are allowed when justified by a comment.

## Testing
- Test framework: xUnit v3 (`xunit.v3`) on Microsoft.Testing.Platform. The runner is configured in `global.json`.
- Test projects use `OutputType` Exe, `IsPackable` false, `IsTestProject` true and reference only `xunit.v3` and the project under test. Exception: `Testcontainers.*` packages for integration tests against a real database, justified by a comment in the csproj. No `Microsoft.NET.Test.Sdk`, no VSTest adapters, no coverlet.
- Test names follow `Method_Scenario_ExpectedResult`.
- One test class per topic, named `<Topic>Tests`, one class per file with the same file name. Never name a test class like a BCL type (`Convert`, `Count`, `Group`) or like a namespace.
- Test namespaces follow the Namespaces section. Shared test helpers go into a `Commons` folder, the shared base class is called `Base`.
- Cover edge cases (empty input, boundaries, cycles in graphs, date/time boundaries such as DST changes and midnight crossings).

## Repository Standards
- Solution format is `.slnx`, located in the repository root together with `Directory.Build.props`, `Directory.Packages.props`, `global.json` and `README.md`.
- Layout: `<Repo>/<Repo>.csproj` and `<Repo>.Tests/<Repo>.Tests.csproj` directly below the root. No `src/` folder.
- Solution folders: `/Additionals/` for build and repository files, `/Tests/` for all test projects, one folder per role (`/Services/`, `/App/`, `/Modules/`).
- Sample and tool projects set `IsPackable` to false and have no `PackageId`, unless a tool is meant to be packed, because `Publish.ps1` packs every project with a `PackageId`.
- Partial classes are split into one file per topic: `Extensions.<Topic>.cs`.
- All text files use CRLF, except `*.sh` (LF, bash fails on CRLF). `.gitattributes` contains `* text=auto`, Docker apps also `*.sh text eol=lf`.
- These files are deployed centrally and overwritten by the next deployment: `.editorconfig`, `.github/copilot-instructions.md`, `global.json`, `CLAUDE.md`, `.github/prompts/cleanup-repo.prompt.md`, `Tidy.bat`, `Publish.bat`, `Publish.ps1`. Do not edit them in a repository, change them in the SolutionTemplates repository instead.
- Release output goes to the git ignored folder `_Publish` next to the solution. Never commit it.

### NuGet libraries
- `PackageId` is `budul.<Repo>`. Required properties: `Version`, `Description`, `PackageTags` (separated by `;`), `PackageProjectUrl`, `RepositoryUrl`, `PackageReadmeFile` (README.md from the repository root, packed via `<None Include="..\README.md" Pack="true" PackagePath="\" />`) and `GenerateDocumentationFile` true.
- `Version` is a literal `x.y.z` in the csproj or in the nearest `Directory.Build.props`. `Publish.ps1` reads it by regex and bumps the minor version, so never derive it from `AssemblyVersion` or computed values. A breaking change needs a manual major bump and a Migration section in the README.
- README order: title, badges (NuGet, License), short description, installation (`dotnet add package`, target framework), features or usage, migration (only after a major bump), build and test, license.

### Applications
- Apps (no `PackageId`) have no package metadata, no `Publish.*` and no XML documentation requirement. All other rules apply.
- Docker apps (repository with a `Dockerfile`) follow `.github/deploy-standard.md`. Deviations are named as technical debt.
- Docker apps receive these files centrally and they are overwritten by the next deployment: `.github/deploy-standard.md`, `.github/workflows/build.yml`, `.github/workflows/deploy.yml`, `_Server/update.sh`, `_Server/pre-deploy.sh`, `_Server/export.sh`. `Dockerfile`, `docker-compose.yml` and the app specific lines of `.dockerignore` stay per app.

## Changes & Reviews
- In the IDE, edit files directly. In chat, deliver complete files (as a ZIP in the repository folder structure if possible), never diffs or snippets.
- Refactoring preserves behaviour. List findings first, including a table `old name -> new name`, and change code only after approval.
- If critical code lacks tests, add them before refactoring.
- Run CSTidy before reviewing style, do not spend effort on what it or `.editorconfig` already handles.
- Shell commands for the developer are PowerShell.
- Point out technical debt, potential bugs and simplifications made, explicitly and briefly.
