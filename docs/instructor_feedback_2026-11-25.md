# Instructor feedback on the full proposal — Pierre Boulanger, 2026-11-25 (to Team 6)

Recorded 2026-12-11 from the email Tim shared. Paraphrased as actionable points; the original email stays in the team's inbox.

## Feasibility and schedule
- Feasible for **December 16**: one house, one fire location, two routes, starting from an existing Unity house simulator.
- Map the six-week plan onto real dates: fire, smoke and map integrated by ~Dec 2; Cardboard selection and teleporting by ~Dec 6; pilot Dec 8–12.
- Confirm the source project opens in Unity 6 **with the Cardboard XR Plugin**, and that its assets are licensed for reuse.
- Smoke particles are a phone risk: large overlapping transparent particles cause overdraw. Use **distance fog plus a few cheap smoke cards**, and set emitter counts by profiling on the actual phone.
- Settle the study approval question with the instructor; plan a **fallback pilot with fewer participants**.

## Team and equipment
- Name owners for five areas: (1) environment and fire/smoke/alarm effects; (2) scenario manager, map and doors; (3) Cardboard interaction, teleporting and phone performance; (4) logging, study protocol and analysis; (5) integration, testing and the report.
- One phone model for study and demo, **preferably Android** (avoids the 7-day iOS signing expiry); must have a gyroscope and reach **60 FPS** with the house loaded.
- Check the viewer has a working input button; otherwise rely on dwell selection. Use a head strap and headphones.
- The desktop build is a debugging fallback, **not the deliverable**.

## Requested improvements
- With two routes and one attempt, route errors will be 0 or 1 for almost everyone. Add **three or four junctions** with a mix of blocked and open passages and **a door that leads into smoke**, so the measure has range.
- Make hazards perceptible: **spatialised** fire crackle and alarm; **smoke that reduces visibility as the player approaches**; a door that is **hot to "touch"** via gaze.
- A **"stay low" button** that lowers the camera under the smoke layer.
- Test map text readability at Cardboard resolution on the phone early.
- **Log full position traces** as well as decision events, and draw each group's routes on the floor plan — the most persuasive figure for demo and report.
