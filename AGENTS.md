# Repository development

## Native build runner

Use `./build.sh` from the repository root or `build.cmd` from Windows cmd.
The launcher publishes the Build project on demand and reuses its executable in
`.artifacts/build/`. Run `./build.sh --schema` to list commands and options,
`./build.sh ci --explain` to inspect the verification stages, and `./build.sh ci` to run them.
