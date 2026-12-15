using UnityEngine;

namespace Katarune.Avatar
{
    // Incremental forward travel from the supplied 60 Hz shared clips (1 unit = 1e-5).
    // MotionT.z is constant on RunStopL. Use only the advancing envelope of RootT.z
    // there, excluding the settling sway. Ignore the duplicate key beyond m_StopTime.
    internal sealed class BrakeCurve
    {
        internal static BrakeCurve For(PrefabLocomotion.Form form, string transition)
        {
            BrakeCurve ByForm(BrakeCurve lady, BrakeCurve girl, BrakeCurve loli) => form switch
            {
                PrefabLocomotion.Form.Lady => lady,
                PrefabLocomotion.Form.Girl => girl,
                PrefabLocomotion.Form.Loli => loli,
                _ => throw new System.ArgumentOutOfRangeException(nameof(form))
            };
            return transition switch
            {
                "walk" => ByForm(LadyWalkStopL, GirlWalkStopL, LoliWalkStopL),
                "run" => ByForm(LadyRunStopL, GirlRunStopL, LoliRunStopL),
                "sprint" => ByForm(LadySprintStopL, GirlSprintStopL, LoliSprintStopL),
                "sprint-to-run" => ByForm(LadySprintToRun, GirlSprintToRun, LoliSprintToRun),
                "run-to-walk" => ByForm(LadyRunToWalk, GirlRunToWalk, LoliRunToWalk),
                _ => throw new System.ArgumentOutOfRangeException(nameof(transition))
            };
        }

        private readonly float[] _travel;
        internal float Duration => (_travel.Length - 1) / 60f;

        // Integrate the fraction of incoming speed still present over the target gait.
        // Normalization cancels the humanoid scale. Short end windows suppress key noise.
        private BrakeCurve(bool moving, int frames, params int[] deltas)
        {
            _travel = new float[frames + 1];
            float start = 0, end = 0;
            for (int i = 0; i < 4; i++)
            {
                start += deltas[i] * .25f;
                if (moving) end += deltas[frames - 1 - i] * .25f;
            }
            for (int i = 0; i < frames; i++)
            {
                float weight = i < deltas.Length ? Mathf.InverseLerp(end, start, deltas[i]) : 0f;
                _travel[i + 1] = _travel[i] + weight / 60f;
            }
        }

        internal float Travel(float seconds)
        {
            float frame = Mathf.Clamp(seconds * 60f, 0f, _travel.Length - 1);
            int i = Mathf.Min((int)frame, _travel.Length - 2);
            return Mathf.Lerp(_travel[i], _travel[i + 1], frame - i);
        }

        private static readonly BrakeCurve LadyWalkStopL = new(false, 90,
            1075, 1064, 1075, 1064, 1075, 1075, 948, 1006, 913, 671, 520, 532, 555, 578,
            590, 590, 613, 601, 613, 613, 601, 601, 601, 578, 567, 543, 532, 509,
            486, 451, 428, 393, 347, 324, 278, 231, 185, 127, 93, 23);
        private static readonly BrakeCurve LadyRunStopL = new(false, 85,
            762, 762, 738, 738, 762, 821, 750, 680, 633, 645, 680, 680, 633, 551,
            387, 293, 281, 258, 234, 211, 176, 141, 106, 59, 12);
        private static readonly BrakeCurve LadySprintStopL = new(false, 115,
            9134, 9090, 9112, 9751, 10788, 11428, 11362, 11031, 10943, 11009, 11208, 11318, 11163, 10766,
            10832, 11296, 11434, 11251, 10733, 9872, 8703, 7203, 6089, 5604, 5173, 4787, 4445, 4148,
            3894, 3684, 3530, 3397, 3331, 3296, 3331, 3375, 3309, 3155, 2978, 2846, 2736, 2603,
            2515, 2449, 2383, 2339, 2316, 2294, 2317, 2206, 2042, 1908, 1809, 1710, 1633, 1566,
            1500, 1445, 1390, 1346, 1302, 1246, 1213, 1180, 1125, 1092, 1059, 1026, 971, 949,
            904, 860, 827, 783, 739, 695, 640, 596, 540, 485, 441, 386, 353, 298,
            276, 232, 199, 165, 132, 121, 88, 66, 55, 44, 22, 11, 11);
        private static readonly BrakeCurve LadySprintToRun = new(true, 48,
            10284, 10177, 10146, 10192, 10330, 10544, 10834, 11186, 11491, 11690, 11827, 11858, 11827, 11705,
            11675, 11797, 11889, 11934, 11950, 11950, 11889, 11812, 11705, 11552, 11369, 11170, 10911, 10651,
            10238, 9780, 9398, 9107, 8863, 8710, 8634, 8649, 8695, 8863, 9077, 9260, 9306, 9352,
            9382, 9413, 9413, 9428, 9413, 9383);
        private static readonly BrakeCurve LadyRunToWalk = new(true, 131,
            9010, 9026, 8887, 8749, 8687, 8672, 8657, 8657, 8687, 8749, 8810, 8964, 9164, 9287,
            9302, 9256, 9118, 8887, 8595, 8195, 7842, 7596, 7381, 7211, 7073, 6965, 6919, 6904,
            6919, 6965, 7073, 7150, 7042, 6735, 6550, 6458, 6104, 5520, 5013, 4736, 4367, 3982,
            3536, 3044, 2629, 2337, 2168, 2137, 2230, 2322, 2322, 2322, 2291, 2245, 2199, 2122,
            2045, 1984, 1984, 1999, 1984, 1968, 1984, 1984, 1968, 1968, 1968, 1968, 1968, 1968,
            1953, 1968, 1953, 1953, 1953, 1968, 1953, 1953, 1937, 1953, 1953, 1953, 1937, 1953,
            1953, 1937, 1953, 1953, 1937, 1953, 1953, 1937, 1953, 1953, 1937, 1953, 1953, 1953,
            1953, 1953, 1953, 1953, 1953, 1968, 1953, 1968, 1968, 1953, 1968, 1968, 1984, 1968,
            1984, 1968, 1984, 1983, 1984, 1999, 1984, 1999, 1999, 2045, 2122, 2199, 2245, 2276,
            2306, 2306, 2306, 2291, 2260);
        private static readonly BrakeCurve GirlWalkStopL = new(false, 100,
            1092, 1106, 1120, 1134, 1120, 1092, 1092, 1050, 1008, 980, 896, 840, 770, 728,
            686, 658, 644, 630, 616, 588, 574, 546, 546, 518, 490, 490, 476, 490,
            476, 476, 448, 448, 406, 392, 350, 322, 266, 238, 252, 224, 238, 224,
            210, 210, 196, 196, 168, 168, 154, 140, 112, 112, 84, 70, 56, 28,
            14);
        private static readonly BrakeCurve GirlRunStopL = new(false, 85,
            988, 1026, 1007, 969, 893, 855, 722, 608, 475, 361, 228, 152, 133, 228,
            171, 133, 114, 114, 114, 114, 133, 95, 57, 19);
        private static readonly BrakeCurve GirlSprintStopL = new(false, 115,
            10463, 10404, 10427, 11155, 12351, 13078, 13008, 12726, 12644, 12374, 12363, 12374, 11905, 10943,
            10380, 10463, 10357, 10111, 9700, 9125, 8375, 7483, 6862, 6627, 6416, 6193, 5982, 5783,
            5571, 5395, 5208, 5020, 4856, 4680, 4528, 4363, 4199, 4011, 3824, 3636, 3425, 3214,
            2991, 2780, 2545, 2299, 2076, 1818, 1560, 1384, 1290, 1220, 1161, 1103, 1067, 1009,
            985, 938, 915, 880, 844, 821, 798, 774, 739, 727, 692, 680, 645, 633,
            598, 575, 563, 528, 504, 481, 446, 422, 387, 352, 317, 293, 246, 223,
            199, 164, 141, 117, 106, 82, 70, 47, 35, 23, 23, 12);
        private static readonly BrakeCurve GirlSprintToRun = new(true, 48,
            11793, 11728, 11695, 11744, 11826, 11956, 12152, 12380, 12625, 12772, 12821, 12804, 12690, 12495,
            12429, 12511, 12592, 12609, 12609, 12576, 12527, 12429, 12299, 12136, 11956, 11744, 11483, 11206,
            10782, 10325, 9917, 9607, 9363, 9183, 9102, 9069, 9118, 9265, 9477, 9591, 9624, 9624,
            9640, 9640, 9640, 9640, 9640, 9640);
        private static readonly BrakeCurve GirlRunToWalk = new(true, 97,
            9619, 9605, 9619, 9619, 9633, 9619, 9619, 9633, 9619, 9633, 9619, 9633, 9619, 9619,
            9633, 9619, 9605, 9619, 9605, 9605, 9605, 9605, 9590, 9590, 9576, 9576, 9576, 9393,
            9138, 8997, 8347, 7726, 6342, 5494, 4887, 4463, 4124, 3856, 3616, 3347, 3121, 2910,
            2768, 2613, 2528, 2472, 2429, 2429, 2472, 2415, 2246, 2119, 2048, 1977, 1977, 1992,
            2062, 2076, 2076, 2076, 2076, 2076, 2076, 2062, 2076, 2076, 2076, 2076, 2076, 2076,
            2076, 2076, 2076, 2062, 2076, 2076, 2076, 2076, 2076, 2076, 2076, 2076, 2062, 2076,
            2076, 2076, 2076, 2076, 2076, 2076, 2076, 2076, 2062, 2076, 2076, 2076, 2076);
        private static readonly BrakeCurve LoliWalkStopL = new(false, 75,
            1126, 1143, 1126, 1143, 1126, 750, 786, 822, 840, 875, 875, 911, 929, 947,
            965, 965, 965, 983, 983, 983, 983, 965, 965, 965, 929, 929, 911, 893,
            875, 840, 822, 768, 768, 715, 679, 643, 590, 554, 500, 464, 393, 357,
            286, 232, 161, 107, 36);
        private static readonly BrakeCurve LoliRunStopL = new(false, 75,
            1900, 2134, 2104, 1871, 1856, 1929, 1958, 1914, 1768, 1534, 1198, 935, 804, 731,
            687, 701, 658, 585, 541, 526, 482, 468, 424, 409, 424, 424, 409, 292,
            146, 88, 15);
        private static readonly BrakeCurve LoliSprintStopL = new(false, 135,
            11457, 11441, 11504, 11614, 11661, 11645, 11708, 11677, 11394, 11159, 11112, 11065, 11002, 10923,
            10845, 10735, 10327, 9872, 9715, 9605, 9448, 9448, 9370, 9354, 9825, 11018, 11237, 11363,
            11379, 11316, 11159, 10892, 10562, 10107, 10311, 11096, 11692, 12085, 12273, 12242, 12053, 11614,
            11002, 10201, 9166, 7957, 6545, 4912, 3092, 1083);
        private static readonly BrakeCurve LoliSprintToRun = new(true, 52,
            15477, 15578, 15638, 15688, 15698, 15668, 15628, 15548, 15437, 15296, 15126, 14924, 14703, 13859,
            12693, 11970, 11648, 11753, 11920, 11900, 11859, 11779, 11739, 11658, 11598, 11477, 11397, 10975,
            10452, 10332, 10573, 11196, 11658, 11719, 11739, 11779, 11819, 11839, 11859, 11900, 11900, 11940,
            11920, 11960, 11940, 11960, 11940, 11940, 11940, 11920, 11899, 11880);
        private static readonly BrakeCurve LoliRunToWalk = new(true, 85,
            12186, 12186, 12202, 12186, 12186, 12186, 12186, 12186, 12202, 12186, 12234, 12298, 12346, 12330,
            12314, 12234, 12122, 11994, 11835, 11003, 10091, 9899, 9835, 9660, 9803, 10171, 10363, 10251,
            9883, 9484, 9244, 8892, 8460, 7884, 7197, 6493, 6013, 5661, 5198, 4606, 4030, 3630,
            3310, 3071, 2879, 2639, 2319, 2143, 2095, 2159, 2207, 2175, 2287, 2367, 2399, 2431,
            2511, 2607, 2815, 2959, 3055, 3023, 3071, 3119, 3071, 2879, 2719, 2623, 2543, 2447,
            2367, 2239, 2143, 2047, 2015, 2031, 2015, 1983, 1967, 1951, 1983, 1983, 1967, 1999,
            2063);
    }
}
