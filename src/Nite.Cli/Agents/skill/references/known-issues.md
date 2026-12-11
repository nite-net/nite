# Known issues

Problems that come from tools NiteFx runs on top of.

## `nite watch` exits when a file is added to `wwwroot`

Symptom: `dotnet watch` prints `File added: ./wwwroot/...` and then
`An unexpected error occurred: System.InvalidOperationException: Unexpected true - file
HotReloadMSBuildWorkspace.cs line 158`. This is a `dotnet watch` bug (dotnet/roslyn#84062) that
shows on some SDK builds. Editing or deleting files in `wwwroot`, and adding files elsewhere,
is fine.

Workaround: stop `nite watch`, add the files, start it again. If it keeps happening, add this
to the project file (changes to those files are then not picked up while watching):

```xml
<ItemGroup>
  <Content Update="wwwroot/**" Watch="false" />
</ItemGroup>
```

## A new endpoint in `Program.cs` does nothing under `nite watch`

`nite watch` restarts the app for edits that hot reload cannot apply, and the page reloads when
it is back (about 10 seconds). If you ran plain `dotnet watch`, press Ctrl+R to restart.

## Plain `dotnet watch` reloads the page on every C# change

Use `nite watch`. It turns off dotnet's own browser script so client state survives API-only
changes.

## Type errors do not show in the browser

esbuild strips types without checking them. Run `tsc --noEmit` for type errors.

## A package with an install script warns once

NiteFx never runs `preinstall`, `install` or `postinstall` scripts. Native Node.js addons
(`bcrypt`, `better-sqlite3`, `node-sass`, ...) cannot work in a browser. Do that work in
ASP.NET Core, and use `sass` instead of `node-sass`.
