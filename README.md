# CPR Director — Interactive 3D CPR Training Simulation (Unity)

An open-source 3D CPR training simulation built in Unity to make basic emergency response education accessible without requiring physical manikins or in-person workshops.

## What It Covers
The simulation walks users step-by-step through a real-world hands-only CPR scenario:
1. **Sudden collapse** — Camera zoom and scene setup
2. **Check responsiveness** — Tap and shout (*"Hey! Can you hear me?"*)
3. **Call 108** — Bystander call dialogue bubble (localized for India's emergency number, easily customizable)
4. **Check breathing** — Up to 10-second breathing check
5. **Hand position & compressions** — Centre of chest target marker, 3 cycles of 30 compressions (5–6 cm depth, 100–120/min) with a live depth guide, close-up picture-in-picture view, and synchronized voiceovers/subtitles
6. **Ambulance arrival & closing card** — Automated spline/point-based arrival with siren fade-in and a quick-reference end card

## Included Scripts
- `CPRDirector.cs` — Main timeline director managing animation layers (`PlayableGraph`), camera transitions, dialogue, subtitles, step progress bar, depth guide, and ambulance timing.
- `CPRCloseupPiP.cs` — Runtime RenderTexture picture-in-picture close-up camera overlay for Cycle 2 compressions.
- `BystanderCallBubble.cs` — World-to-screen speech bubble anchored to the bystander during the emergency call.
- `AmbulanceArrival1.cs` — Point-to-point ambulance arrival with flashing lights and siren audio.
- `CharacterMaterialFixer.cs` — Unity Editor utility to convert extracted Mixamo character materials to URP/Lit cleanly.

## License
MIT License
