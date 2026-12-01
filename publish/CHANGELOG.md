- v1.70
  - Adds condition support for logging. Thanks JPValheim!
  - Fixes conditions evaluating long integer values incorrectly. Thanks Maxime!
  - Fixes saving data files not always refreshing value groups correctly. Thanks Maxime!
  - Fixes poke limit being applied before connected check. Thanks Maxime!
  - Fixes terrain actions. Thanks Maxime!
  - Fixes banned locations using wrong distance value. Thanks Maxime!

- v1.69
  - Fixes possible save error when loading another world during the same session.
  - Fixes terrain actions resetting snow timer.
  - Fixes terrain actions not working (because of the snow timer). Thanks JPValheim!
  - Fixes terrain actions applying paint incorrectly for already painted terrain. Thanks JPValheim!
  - Fixes delayed pokes affecting swapped objects. Thanks JPValheim!
  - Fixes delayed pokes sometimes not being restored correctly after reloading the world. Thanks JPValheim!

- v1.68
  - Fixed for the new update. Thanks Maxime!

- v1.67
  - Adds support for spawning blueprints (`.blueprint` and `.vbuild` files) by using the file name as a prefab in `spawn` and `swap`.
  - Adds `blueprintVerticalDelay`, `blueprintHorizontalDelay`, `blueprintSectorDelay` and `blueprintDelayStep` fields to `spawn` for gradually spawning blueprint objects.
  - Fixes location matching not working for EWD cloned locations. Thanks Maxime!
  - Optimizes performance of queue for delayed operations.

- v1.66
  - Changes server side data feature to be always enabled (simplifies code).
  - Improves performance of file change detection. Thanks Maxime!
  - Fixes server owned feature not working correctly. Thanks Maxime!
  - Fixes server side data not being saved correctly. Thanks Maxime!
  - Fixes delayed ownership being non-deterministic (possibly fixes rare edge cases).

- v1.65
  - Adds wildcard support to `locations` and `bannedLocations` fields. Thanks Zeall!
  - Adds wildcard support to conditions. Thanks Zeall!
  - Adds support for getting "Server chat" name from Server Devcommands mod. Thanks Zeall!
  - Fixes single letter not working as datetime format. Thanks Zeall!
  - Fixes attaching not working. Thanks Zeall!
  - Fixes `bannedKeys` not working correctly with multiple keys. Thanks Zeall!
  - Fixes wildcards not working on hash data type. Thanks Zeall!

- v1.64
  - Improves `<pokecount>` to allow getting count of specific poke. Thanks Zeall!
  - Improves `<pokecount>` to support value groups. Thanks Zeall!
  - Fixes item custom data not working on filters. Thanks Zeall!
  - Fixes `drops` not working if the server has no build cost. Thanks Zeall!
  - Fixes data changes by EWP not triggering `change` even when `triggerRules` was set. Thanks Zeall!
  - Fixes `<pokecount>` not working like `<objectcount>`. Thanks Zeall!
  - Fixes items data to use inventory size of the created object (instead of the original object). Thanks Zeall!
