## SlavRim.ModSdk

MSBuild SDK for RimWorld mods.

### Consumer usage

Pin the SDK in `global.json`:

```json
{
  "msbuild-sdks": {
    "SlavRim.ModSdk": "<latest>"
  }
}
```

Replace `<latest>` with the latest version from nuget.org. You can find it with:

```powershell
dotnet package search SlavRim.ModSdk --exact-match
```

Then use it as the project SDK:

```xml
<Project Sdk="SlavRim.ModSdk">
	<PropertyGroup>
		<ModName>MyMod</ModName>
	</PropertyGroup>
</Project>
```

The mod root is the folder containing `versions.json`. Generated files live in
`Generated/` and are produced by `SlavRim.ModTool`.

Game assemblies are publicized by default with `Krafs.Publicizer`. Set
`PublicizeGameAssemblies=false` to disable it.

See `ExampleMod/` for a complete standalone consumer repository that pins
`SlavRim.ModSdk` and `SlavRim.ModTool` from NuGet.
