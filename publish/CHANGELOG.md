- v1.71
  - Breaking change: main `data` no longer appies to `spawn`. Use `spawn.data` instead.
  - Adds support for negative argument indices in functions. Thanks JPValheim!
  - Adds more graceful error recovery. Thanks JPValheim!
  - Lots of small optimizations. Thanks JPValheim!
  - Fixes cleared server side data not being saved. Thanks JPValheim!
  - Fixes persisted pokes not being cleared properly. Thanks JPValheim!
  - Fixes custom alt biomes not working. Thanks JPValheim!
  - Fixes some RPC handlers using wrong arguments. Thanks Maxime!
  - Fixes wildcard state triggers not working correctly. Thanks Maxime!
  - Lots of other fixes too by JPValheim and Maxime.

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
