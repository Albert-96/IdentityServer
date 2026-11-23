# Accessibility Checklist

WCAG 2.2 AA applies to login and self-service screens. Use the same interaction checks for admin screen designs. Verify these items during implementation and review.

- [ ] Complete sign-in, tenant discovery, consent, invitation, MFA, self-service, and tenant creation using only a keyboard. Verify visible focus and ensure sticky headers and dialogs do not hide it.
- [ ] Verify screen readers announce headings, landmarks, field labels, required inputs, validation summaries, and loading or completion states.
- [ ] Keep text and non-text contrast sufficient. Use text with icons and color to communicate errors and status.
- [ ] Verify sign-in and self-service reflow at narrow widths, and check admin narrow views for readable content and reachable controls.
- [ ] Verify target size and spacing, logical focus order, and focus return after dialogs. Avoid pointer-only actions.
- [ ] Allow password manager and paste support in applicable authentication fields. Check alternative authentication and recovery options.
- [ ] Identify errors in text and keep input available for correction. Preserve safe values when moving back between tenant creation steps.
- [ ] Verify screen readers announce organization discovery, consent scope labels, and the effect of session and grant revocation.
- [ ] Validate with automated checks and manual keyboard and screen-reader walkthroughs before claiming conformance.

## Sources

- [Approved requirements](../requirements-analysis/requirements.md), NFR8
- [Approved stories](../user-stories/stories.md)
- [Mockup decisions](refined-mockups-questions.md)
