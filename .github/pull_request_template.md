## Summary
<!-- Briefly describe what this pull request changes and why. -->

## Linked Issue
<!-- e.g., Closes #12 -->

## Type of Change
- [ ] Bug fix (`fix:`)
- [ ] New feature (`feat:`)
- [ ] Security hardening or test (`security:`)
- [ ] Documentation update (`docs:`)
- [ ] Refactor / chore / CI (`refactor:`, `chore:`, `ci:`)

## Verification Checklist
- [ ] `dotnet build OpenPulse.sln --configuration Release` passes with **0 warnings / 0 errors**
- [ ] `dotnet test OpenPulse.sln --configuration Release` passes (Unit + Testcontainers Integration/Security/Performance)
- [ ] Frontend checks pass (`npm run type-check`, `npm run lint`, `npm test`, `npm run build`)
- [ ] Security & isolation verified (no IDOR regressions, SSRF guards intact, zero secrets logged or committed)
- [ ] Relevant documentation (`README.md`, `docs/`, `CHANGELOG.md`) updated if behavior or configuration changed
