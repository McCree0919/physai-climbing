# G1-15 A to E preregistration

English translation of the protocol from the independent worktree based on `1585e99`. Freeze the 23-joint G1, ideal palm point attachments, existing hip collision exception, 2 ms step, 60 s cap, standard materials, stable stance (S) and hand support (H). No training, Unity changes, external assistance, in-episode resets or teleportation. Evaluate 120 new generated layouts once, with selection blind to outcomes. Use only past geometry and registered development examples for development. Record technical failures separately. Preserve every case and the frozen version regardless of performance.

## A. Geometry and routes

Use roster15 seed 150417 in order. Include 20 single-level, 32 offset, 40 forced-turn, 16 dead-end alternative and 12 out-of-range cases. Use one central start per layout. All 2 to 6 submitted crates participate in physics. The route uses fixed large crates facing forward. Fixed small crates, rotated crates and side branches also collide. Two levels reach 1.5 m. Include distant starts and two base-gap conditions. Record deduplication and geometry rejections. Rejections cannot count as ascents. The study covers forward climbs on standard large crates only.

## B. Selecting a new grip

Test palm midpoints at plus or minus 2, 4, 6, 8, 10 and 12 cm per level. Adjust feet accordingly. Once stable on the first crate, measure loads, speed, foot positions and the next rim to select the upper grip. Create all candidate attachments before simulation and switch only among these during interventions.

Run online and fixed once each from identical initial states and first grips. Fixed prohibits lateral shifts. If the grip cannot continue, stop safely on level one and record no successor. Require measured midpoints within 1 mm of their targets, independent physics checks, S and H on both levels and valid grip and release order. Forced turns also require opposite signs and at least 39 mm separation.

Count all failures. Require at least 75% on the first 108 geometric candidates and at least 60% on the 40 forced turns. Report all 120 and the 12 unsupported classifications separately. Use the union of successes from both methods to identify physically demonstrated solutions. Geometry alone cannot establish solvability.

## C. Movement controls

Select the four most distant single starts, first four offset and turn layouts each, and four detours with the largest clear gap from the first crate to the rear base. Break ties by ID. Add two controls per case.

- Disable attachments with commands unchanged. Retain natural palm contact.
- Use the independent legs13 jump and balance controller. Report any hand contacts.

Score ascent by S and physical validity. Record first-level arrival, hand support, lift-off, mantle, release and stance separately. Attachment failures establish dependence for the tested controller only. Keep invalid and interrupted trajectories.

## D. Failure and recovery

Continue the same simulation without rewinding. Use eight starts per intervention in registration order, match pre-trigger states, alternate sides and score missing triggers as zero.

- On the first eight turn layouts, offset the initial one-hand reach 20 mm upward. On the next eight, offset it 20 mm outward. Observe failed locking, continued support by the other hand and renewed contact at the same point.
- On the first eight offset layouts, deny the planned upper grip after stabilization on level one. Recovery must reach another physical contact pair and stabilize. With recovery disabled, stop safely. Do not change colliders.
- On the first eight detours, raise the first alternating ground touchdown command by 15 mm after both hands attach to the first crate. Compare stopping, feedback search and original timing. Report open-loop outcomes separately.

The primary recovery rate requires a trigger, paired evidence, recovery and independent final acceptance out of 32. Target at least 70%. Report subgroups separately. The intervention does not establish recovery from arbitrary falls.

## E. Regression and verification

Retest all 72 G1-14 starts, including 71 geometry-policy successes and one failure. Recheck 180 G1-13E.2 starts and the G1-14 controlled regrip group. Report same-policy retention separately from new-planner performance. Retain every original success. Count strict physics failures as failures and separately report controller successes overturned by verification. Do not tune against new failures and replace results. Verify live editing independently. Leave participant-created tasks to actual participants.
