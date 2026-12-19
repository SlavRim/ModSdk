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

A build packages the mod into `build/<ModName>/`, updating it incrementally: files
deleted from `Assets/` are removed, and the output of other game versions is kept, so
the folder holds every version built so far. `-p:Deploy=true` mirrors that folder into
`<GameDir>/Mods/<ModName>/`. The SDK refuses to deploy into a folder that contains or is
inside the mod source, or that holds a `.git` folder or `versions.json`.

### Updating the SDK

Use `SlavRim.ModTool` to update both the SDK pin and the local tool manifest:

```powershell
dotnet tool restore
dotnet tool run rim-mod-tool -- update
```

Or, with a global installation:

```powershell
dotnet tool install -g SlavRim.ModTool
rim-mod-tool update
```

`rim-mod-tool update`:

- queries nuget.org for the latest stable `SlavRim.ModSdk` and `SlavRim.ModTool`
- updates `global.json`
- updates `.config/dotnet-tools.json`
- creates either file when missing
- runs `dotnet tool restore`
- with `-g`/`--global`, also updates the globally installed `SlavRim.ModTool` to the same version

It does not downgrade a pin that is newer than the latest published version.

Use `--check` in CI to fail when the pins are out of date:

```powershell
rim-mod-tool update --check
```

Game assemblies are publicized by default with `Krafs.Publicizer`. Set
`PublicizeGameAssemblies=false` to disable it.

Release builds are deterministic: the same commit produces byte-identical assemblies
and PDBs on any machine, regardless of where the mod or the NuGet cache is located.
Release builds map source paths to `/_/`; debug builds keep real paths so debuggers
find the sources. Set
`DeterministicPaths=true` or `false` to override.

See [ExampleMod](https://github.com/SlavRim/ExampleMod) for a complete standalone consumer repository that pins
`SlavRim.ModSdk` and `SlavRim.ModTool` from NuGet.
