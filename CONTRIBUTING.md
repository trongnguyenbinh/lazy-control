# Contributing

Open an issue before a large change, so that nobody works in vain. Issues may be in English or Vietnamese.

## Steps

1. Branch from `main`: `feat/…`, `fix/…`, `docs/…` or `ci/…`.
2. Write the test first where a test can show the fault.
3. Run the checks below.
4. Open a pull request and fill in the template, with what you tried on real devices.

Pull requests are squashed into one commit. `main` always builds and passes its tests.

```sh
cargo fmt --all --check
cargo clippy --workspace --all-targets -- -D warnings
cargo test --workspace
macos/Checks/run.sh
ios/Checks/run.sh
(cd android && ./gradlew :core:build :app:testDebugUnitTest)
dotnet test windows/tests/LazyControl.Tests
```

The two `Checks` need a Mac, `dotnet test` needs Windows. Run what belongs to your change; CI runs everything. The [readme](README.md#build) says how to build each app.

## Rules of the code

- English in code, documents and commits. Text the user reads is in English and Vietnamese: add it to both files in `crates/app/words` under the same key, never into the code. A test checks this. The Windows app has its texts in `windows/src/LazyControl.Core/strings`, the Android app in `values` and `values-vi`.
- Names explain the code; there are no comments.
- A new library needs a reason and a licence that fits Apache-2.0, so no GPL, and LGPL only for system libraries that are linked dynamically. `cargo deny check` tells for the Rust parts.
- Never write typed keys, copied text, names of devices or addresses to a log or file.
- A change of `README.md` goes into `docs/readme/README.vi.md` too, in the same pull request.
- A change of the protocol goes into `protocol/` first, with samples. Where an app does something else, `docs/contract-differences.md` says so.
- No code from projects with another licence unless it fits Apache-2.0 and its origin is named. Code under the GPL never does.

## AI

AI tools are welcome if you say so in the pull request, and if you have read and understood every line. A review by an AI does not replace one by a person.

When a pull request from a branch of this repository opens, Claude reviews it once. `tools/ai_review.py` sends the diff and the changed files to the Claude API and posts the answer as one review with comments. Claude has no tools there: it cannot run, change or approve anything. The script comes from `main`, so a change to it counts only after it is merged. The label `ai-review` asks for another review after new commits. Drafts and forks get none. Its comments are advice: repair what is right, and say briefly why the rest stays.

SonarQube Cloud checks the same pull requests. Neither check is required to merge. Both rest until they are set up.

## Licence

What you send is published under the [Apache License, version 2.0](LICENSE).

Sign off every commit with `git commit -s`. The line `Signed-off-by: Your Name <you@example.com>` says that you agree to the [Developer Certificate of Origin](https://developercertificate.org): you wrote the change, or you have the right to send it under this licence. The name and address become public with the commit; the `noreply` address of GitHub is fine.
