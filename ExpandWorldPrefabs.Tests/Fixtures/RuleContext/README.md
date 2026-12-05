# Rule context regression (in game)

Use a fresh disposable world and an isolated EWP configuration with rule logging enabled.
Copy `expand_prefabs_rule_context.yaml` into `BepInEx/config/expand_world`.
Place exactly one `piece_workbench`, one `wood_stack` and two `stone_pile` ZDOs
within 30 metres of world origin, several metres apart and away from the origin itself.
Ensure there are no other instances of these prefabs within 100 metres of any test object.
The global key event searches from world origin, not the player position.

Run the following console commands once in order, waiting at least 3 seconds
after each (unpaused):

```
setkey ewpctxrule
setkey ewpctxlazy
setkey ewpctxfallback
```

Check `BepInEx/config/expand_world/logs/ewp_context_regression.txt`.
The following records must each occur once, except `nested|0|-1` which occurs twice.
Order of delayed records is not significant. Ticks are placeholders for event time.

```
objectApre|3|0|-1|T1
objectBpre|2|0|-1|T1
objectNonePre|0|0|-1|T1
ewpctxresultobjecta|3|3|2|3|-1|3|2|2|2|-1|T1
ewpctxresultobjectb|2|2|-1|-1|2|2|3|2|1|1|2|3|T1
ewpctxresultobjectnone|0|-1|-1|-1|0|-1|T1
ewpctxresultobjectempty|0|-1|T1
ewpctxresultcancel|true
repeat|1|1
repeat|2|2
nested|0|-1
ewpctxresultglobala|1|1|1|-1|T0
ewpctxresultglobalb|1|1|-1|1|T0
ewpctxresultglobalnone|0|-1|T0
ewpctxresultglobalempty|0|0|T0
lazyNone|0|-1|T2
ewpctxresultlazya|1|1|T2
ewpctxresultlazynone|0|-1|T2
fallback|0|0|-1
self|1|1
target|1|1
selfdedup|1|-1
```

All occurrences of the same T0/T1/T2 placeholder must have identical numeric ticks.
There must be no BAD records or log gaps.
This exercises the actual selection and execution pipeline, including separate rules,
weighted and repeated pokes, weighted/global and fallback rules, skipped rules,
empty slots, delayed execs, nested pokes, direct self/target pokes, final cancel,
selection before chance (a skipped selected rule must not enable fallback), and lazy
object counts including overlapping weighted slots.
The expected counts follow upstream [#26](https://github.com/JereKuusela/valheim-expand_world_prefabs/pull/26)
and [#27](https://github.com/JereKuusela/valheim-expand_world_prefabs/pull/27).
The fixture is not run by NUnit. Use a fresh world/configuration or remove the test
keys, saved test values and previous log before repeating.
