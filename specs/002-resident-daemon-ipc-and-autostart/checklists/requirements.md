# Requirements Checklist — Spec 002

- [x] `FR-10`..`FR-13` mapped to `T001`..`T006`.
- [x] Named Pipe restricted with `PipeOptions.CurrentUserOnly` and `64 KB` bounded payload.
- [x] Single-instance `Mutex` scoped per user SID.
- [x] `SystemEvents.PowerModeChanged` (`PowerModes.Resume`) subscribed and cleanly unsubscribed on disposal.
- [x] Reversible `HKCU\...\Run` autostart tested on isolated synthetic registry key.
