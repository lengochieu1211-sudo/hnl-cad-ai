# HNL CAD MCP Pro — R100–R102.2 DEV candidate
Parent 811db5e23961b2ee53ab557934b8cc0dbabb1581. R102.1 Linux PASS; Windows Go PASS, isolated fixture compilation failed at positional units argument passed to drawing string parameter. Fix test invocation with named units parameter, preserving the wrong-unit rejection assertion. Earlier R102 source regex fix retained. Exact new CI pending.
Branch research/hnl-cad-mcp-pro-dev; MAIN baseline 7dab0482ddd4bf6f0a967aa0f377f9d72845e972.
See R100_R102_AUDIT.md and R102.1_CI_AUDIT.md. No native integration or installer change. SECURITY_RELEASE_HOLD retained; no EXE or Golden.
