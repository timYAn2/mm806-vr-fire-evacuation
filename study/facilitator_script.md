# Facilitator script and run checklist (DRAFT)

> Draft for the team. Do **not** recruit or run participants until the team has confirmed with the
> instructor what the course requires for user testing (consent, ethics review, data handling).

Design: between-subjects, one formal attempt per person, block-randomised (`study/allocation.csv`,
seed 806). Target about 20 adults (proposal); the list has 24 rows so withdrawals do not unbalance groups.
Both groups get the same device, tutorial (map practice only in the map group), fire, signage, start,
controls and time limit. Freeze the build and the analysis code before the first participant.

## Before each session (checklist)

- [ ] Same build as the frozen one (end screen / CONFIG row shows app and Unity version)
- [ ] Phone charged, brightness max, Do Not Disturb on, volume set to the agreed level
- [ ] Headset lenses clean; swivel chair in a clear 2 m area
- [ ] Next unused row of `allocation.csv` → participant code and condition
- [ ] Consent sheet signed (if required) and questionnaire ready
- [ ] Inspector: `showScoreToParticipant` OFF for study builds (route errors not shown to participants)

## Script (read as written)

1. "Thank you for helping. This is a short training simulation of leaving a house during a fire alarm.
   It takes about five minutes. You can stop at any time, for any reason, by saying stop or looking at
   EXIT. There is no right or wrong way to do this; we are testing the system, not you."
2. "You will sit in this chair and turn to look around. To move, look at a glowing circle on the floor
   and keep looking until it fills, or press the button on the headset. Doors open the same way."
3. Select the condition on the briefing panel (or key 1 = map, 2 = no map). Hand over the headset.
4. Let the tutorial run. Do **not** describe the house, the exits or the map content. Answer control
   questions only by repeating the tutorial instruction.
5. During the evacuation, say nothing unless the participant asks to stop or shows discomfort.
6. At the end screen, take the headset. Note the session id shown on the end screen in the private
   log (`data/raw_participants/run_log.csv`: participant code, session id, date, notes).
7. Questionnaire (`questionnaire.md`), then debrief: "The fire blocked the front door; the back door
   led outside. Thank you."

## Stop / exclusion rules (pre-registered)

- Stop immediately on reported nausea, dizziness or distress; record as `quit` (the log does this when
  EXIT is used; if the facilitator removes the headset, press Esc so the log closes as `quit`).
- Exclude from the primary analysis only for technical failure (crash, tracking lost > 10 s, wrong
  condition selected). List every exclusion with its reason in `exclusions.csv` (session_id,reason);
  never drop a session silently. Quits and timeouts are outcomes, not exclusions.
