## SlavRim.ModSdk

MSBuild SDK for RimWorld mods.

### Consumer usage

Pin the SDK in `global.json`:

```json
{
  "msbuild-sdks": {
    "SlavRim.ModSdk": "0.1.0"
  }
}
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

See `ExampleMod/` for a complete standalone consumer repository that pins
`SlavRim.ModSdk` and `SlavRim.ModTool` from NuGet.
