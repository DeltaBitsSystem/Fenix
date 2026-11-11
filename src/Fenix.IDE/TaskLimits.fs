namespace Fenix.IDE

type TaskLimits =
    { MaxRounds: int
      MaxOutputTokens: int
      MaxMinutes: int
      MaxPatches: int }

module TaskLimits =
    let defaults =
        { MaxRounds = 60
          MaxOutputTokens = 100_000
          MaxMinutes = 60
          MaxPatches = 50 }

    let normalize limits =
        { MaxRounds = max 4 (min 500 limits.MaxRounds)
          MaxOutputTokens = max 4_000 (min 1_000_000 limits.MaxOutputTokens)
          MaxMinutes = max 1 (min 480 limits.MaxMinutes)
          MaxPatches = max 4 (min 500 limits.MaxPatches) }
