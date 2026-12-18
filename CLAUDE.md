# VibeClone

Desktop backup application: a graphical interface on top of [rclone](https://rclone.org/), which does the copying. Users define jobs (source, destination, filters), preview what will change, then run them.

Read and follow these pages:

- Architecture and design decisions: @docs/architecture.md
- Commands, conventions, file organization, tests: @docs/contributing.md

Building and publishing: [docs/build-and-publish.md](docs/build-and-publish.md) (read it before changing `tools/` or the updates).

## Rules that are easy to forget

- Code and documentation in English. User interface in English and French, texts in `Localization/Strings*.resx`.
- No MVVM, no data binding.
- Every change to logic comes with tests. Run `dotnet test` before considering a task done.
- After changing what reads or imitates rclone's output, run `dotnet test --filter Category=RealRclone`.
- Update the `Velopack` package and the `vpk` version in `docs/build-and-publish.md` together.

## Documentation

Keep it up to date with the code, and short: what a reader needs, not a list of classes. Details go in code comments. Write each thing in one place and link to it.
