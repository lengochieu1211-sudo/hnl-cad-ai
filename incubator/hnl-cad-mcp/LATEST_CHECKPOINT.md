# R52 source candidate
Parent R51 c9b03d31cc807211cebb1e9554ca82a98576a15c, CI 49517320697 4/4, 242/242, FULL verified. R52 local voice default, explicit legacy Windows option, microphone via WinMM waveaudio, fixed CLI paths and manifest, cancellable worker, draft-only text. Voice pack separately provisioned; actual downloads, inference, microphone and speaker pending. Exact R52 CI required. R51 remains last verified FULL. NOT GOLDEN.

Follow-up adds real asset/inference CI gate, improves recording/processing status, and verifies installed optional voice kit. Requires 5/5 CI for complete candidate; physical microphone/loa remain pending.

CI 49519690674 public asset provisioning passed; real inference semantic check failed. Follow-up adds UTF-8 BOM/codepoint guard for PS5.1 Vietnamese fixture and fixed-sample evidence, pins verified config/model card hashes. No model swap or weakened check. Exact CI required.
