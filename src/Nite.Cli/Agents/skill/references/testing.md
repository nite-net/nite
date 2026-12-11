# Testing client code

`nite test` runs the client's tests with Vitest, configured from `nite.json`. It needs
Node.js on the machine, which is the one place NiteFx uses it.

```bash
nite test                          # run once
nite test Button --watch           # filter by name, watch mode
nite test --coverage
nite test -- --reporter verbose    # everything after -- goes to Vitest
```

- Put tests next to the code (`Button.test.tsx`) or under the client root.
- Install test libraries as dev dependencies with `nite add -D`, for example
  `@testing-library/react`.
- Tests do not type check. Run `tsc --noEmit` for that.
- Server code is tested the usual .NET way (`dotnet test`, `WebApplicationFactory`).
