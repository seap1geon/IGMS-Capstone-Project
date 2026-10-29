# Issue tracker: GitHub

Agreed specs and tickets live in GitHub Issues for `seap1geon/IGMS-Capstone-Project`.
The user delegated the tracker choice on 27 October 2026; GitHub was selected for team visibility.

## Operations

- Prefer the connected GitHub tools for reading issues/comments, creating approved tickets, updating issues and applying available labels. Identify the repository explicitly on each operation.
- Before creating a ticket, check for an existing issue for the same work. Publish agreed requirements and acceptance criteria; unresolved choices belong in a draft first.
- Before publishing local material, exclude credentials, raw tokens, private QA data and machine-specific connection settings.
- Fetch the full issue and relevant comments when a skill asks for a ticket. Preserve the originating requirement separately from conclusions inferred from code.
- Where a required operation is absent from the connector, use authenticated GitHub CLI if available. For multiline content, write a file and pass `--body-file`.
- Use native sub-issues and blocking dependencies when supported. Otherwise use `Part of #N` and `Blocked by: #N` text, and disclose that the relationships are textual.
- When a skill asks to publish a spec, create an issue with the agreed spec. Keep comments, ticket publication and other external writes within the user's authorized workflow.
- PRs as a request surface: no.

## Current capability limits

At setup, the connector can read this private repository. GitHub CLI is absent; connector tools do not expose label creation/listing. Label synchronization remains pending. Do not report labels as created or setup as fully synchronized until verified.

## Review baseline

For the initial invitation review, compare `291845153d1007c34aa24ca32e5ccbc89dd30c26...8c85c14`.
This is the cached `origin/develop` baseline and the reviewed local HEAD on 27 October 2026, not a claim that develop is current on the server. Resolve and record exact revisions for subsequent reviews.
