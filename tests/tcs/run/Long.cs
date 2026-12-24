namespace Long;

// Lists of more items than are there at once while a list is made, and texts of more bytes than a C compiler takes in one string.
record struct Part(int Id, string Name, float Size);

static class Program
{
    static int calls = 0;
    static readonly List<Part> parts = [
        new Part(0, "part 0", 0.5f), new Part(1, "part 1", 1.5f), new Part(2, "part 2", 2.5f), new Part(3, "part 3", 3.5f), new Part(4, "part 4", 4.5f),
        new Part(5, "part 5", 5.5f), new Part(6, "part 6", 6.5f), new Part(7, "part 7", 7.5f), new Part(8, "part 8", 0.5f), new Part(9, "part 9", 1.5f),
        new Part(10, "part 10", 2.5f), new Part(11, "part 11", 3.5f), new Part(12, "part 12", 4.5f), new Part(13, "part 13", 5.5f), new Part(14, "part 14", 6.5f),
        new Part(15, "part 15", 7.5f), new Part(16, "part 16", 0.5f), new Part(17, "part 17", 1.5f), new Part(18, "part 18", 2.5f), new Part(19, "part 19", 3.5f),
        new Part(20, "part 20", 4.5f), new Part(21, "part 21", 5.5f), new Part(22, "part 22", 6.5f), new Part(23, "part 23", 7.5f), new Part(24, "part 24", 0.5f),
        new Part(25, "part 25", 1.5f), new Part(26, "part 26", 2.5f), new Part(27, "part 27", 3.5f), new Part(28, "part 28", 4.5f), new Part(29, "part 29", 5.5f),
        new Part(30, "part 30", 6.5f), new Part(31, "part 31", 7.5f), new Part(32, "part 32", 0.5f), new Part(33, "part 33", 1.5f), new Part(34, "part 34", 2.5f),
        new Part(35, "part 35", 3.5f), new Part(36, "part 36", 4.5f), new Part(37, "part 37", 5.5f), new Part(38, "part 38", 6.5f), new Part(39, "part 39", 7.5f),
        new Part(40, "part 40", 0.5f), new Part(41, "part 41", 1.5f), new Part(42, "part 42", 2.5f), new Part(43, "part 43", 3.5f), new Part(44, "part 44", 4.5f),
        new Part(45, "part 45", 5.5f), new Part(46, "part 46", 6.5f), new Part(47, "part 47", 7.5f), new Part(48, "part 48", 0.5f), new Part(49, "part 49", 1.5f),
        new Part(50, "part 50", 2.5f), new Part(51, "part 51", 3.5f), new Part(52, "part 52", 4.5f), new Part(53, "part 53", 5.5f), new Part(54, "part 54", 6.5f),
        new Part(55, "part 55", 7.5f), new Part(56, "part 56", 0.5f), new Part(57, "part 57", 1.5f), new Part(58, "part 58", 2.5f), new Part(59, "part 59", 3.5f),
        new Part(60, "part 60", 4.5f), new Part(61, "part 61", 5.5f), new Part(62, "part 62", 6.5f), new Part(63, "part 63", 7.5f), new Part(64, "part 64", 0.5f),
        new Part(65, "part 65", 1.5f), new Part(66, "part 66", 2.5f), new Part(67, "part 67", 3.5f), new Part(68, "part 68", 4.5f), new Part(69, "part 69", 5.5f),
        new Part(70, "part 70", 6.5f), new Part(71, "part 71", 7.5f), new Part(72, "part 72", 0.5f), new Part(73, "part 73", 1.5f), new Part(74, "part 74", 2.5f),
        new Part(75, "part 75", 3.5f), new Part(76, "part 76", 4.5f), new Part(77, "part 77", 5.5f), new Part(78, "part 78", 6.5f), new Part(79, "part 79", 7.5f),
        new Part(80, "part 80", 0.5f), new Part(81, "part 81", 1.5f), new Part(82, "part 82", 2.5f), new Part(83, "part 83", 3.5f), new Part(84, "part 84", 4.5f),
        new Part(85, "part 85", 5.5f), new Part(86, "part 86", 6.5f), new Part(87, "part 87", 7.5f), new Part(88, "part 88", 0.5f), new Part(89, "part 89", 1.5f),
        new Part(90, "part 90", 2.5f), new Part(91, "part 91", 3.5f), new Part(92, "part 92", 4.5f), new Part(93, "part 93", 5.5f), new Part(94, "part 94", 6.5f),
        new Part(95, "part 95", 7.5f), new Part(96, "part 96", 0.5f), new Part(97, "part 97", 1.5f), new Part(98, "part 98", 2.5f), new Part(99, "part 99", 3.5f),
        new Part(100, "part 100", 4.5f), new Part(101, "part 101", 5.5f), new Part(102, "part 102", 6.5f), new Part(103, "part 103", 7.5f), new Part(104, "part 104", 0.5f),
        new Part(105, "part 105", 1.5f), new Part(106, "part 106", 2.5f), new Part(107, "part 107", 3.5f), new Part(108, "part 108", 4.5f), new Part(109, "part 109", 5.5f),
        new Part(110, "part 110", 6.5f), new Part(111, "part 111", 7.5f), new Part(112, "part 112", 0.5f), new Part(113, "part 113", 1.5f), new Part(114, "part 114", 2.5f),
        new Part(115, "part 115", 3.5f), new Part(116, "part 116", 4.5f), new Part(117, "part 117", 5.5f), new Part(118, "part 118", 6.5f), new Part(119, "part 119", 7.5f),
        new Part(120, "part 120", 0.5f), new Part(121, "part 121", 1.5f), new Part(122, "part 122", 2.5f), new Part(123, "part 123", 3.5f), new Part(124, "part 124", 4.5f),
        new Part(125, "part 125", 5.5f), new Part(126, "part 126", 6.5f), new Part(127, "part 127", 7.5f), new Part(128, "part 128", 0.5f), new Part(129, "part 129", 1.5f),
        new Part(130, "part 130", 2.5f), new Part(131, "part 131", 3.5f), new Part(132, "part 132", 4.5f), new Part(133, "part 133", 5.5f), new Part(134, "part 134", 6.5f),
        new Part(135, "part 135", 7.5f), new Part(136, "part 136", 0.5f), new Part(137, "part 137", 1.5f), new Part(138, "part 138", 2.5f), new Part(139, "part 139", 3.5f),
        new Part(140, "part 140", 4.5f), new Part(141, "part 141", 5.5f), new Part(142, "part 142", 6.5f), new Part(143, "part 143", 7.5f), new Part(144, "part 144", 0.5f),
        new Part(145, "part 145", 1.5f), new Part(146, "part 146", 2.5f), new Part(147, "part 147", 3.5f), new Part(148, "part 148", 4.5f), new Part(149, "part 149", 5.5f),
        new Part(150, "part 150", 6.5f), new Part(151, "part 151", 7.5f), new Part(152, "part 152", 0.5f), new Part(153, "part 153", 1.5f), new Part(154, "part 154", 2.5f),
        new Part(155, "part 155", 3.5f), new Part(156, "part 156", 4.5f), new Part(157, "part 157", 5.5f), new Part(158, "part 158", 6.5f), new Part(159, "part 159", 7.5f),
        new Part(160, "part 160", 0.5f), new Part(161, "part 161", 1.5f), new Part(162, "part 162", 2.5f), new Part(163, "part 163", 3.5f), new Part(164, "part 164", 4.5f),
        new Part(165, "part 165", 5.5f), new Part(166, "part 166", 6.5f), new Part(167, "part 167", 7.5f), new Part(168, "part 168", 0.5f), new Part(169, "part 169", 1.5f),
        new Part(170, "part 170", 2.5f), new Part(171, "part 171", 3.5f), new Part(172, "part 172", 4.5f), new Part(173, "part 173", 5.5f), new Part(174, "part 174", 6.5f),
        new Part(175, "part 175", 7.5f), new Part(176, "part 176", 0.5f), new Part(177, "part 177", 1.5f), new Part(178, "part 178", 2.5f), new Part(179, "part 179", 3.5f),
        new Part(180, "part 180", 4.5f), new Part(181, "part 181", 5.5f), new Part(182, "part 182", 6.5f), new Part(183, "part 183", 7.5f), new Part(184, "part 184", 0.5f),
        new Part(185, "part 185", 1.5f), new Part(186, "part 186", 2.5f), new Part(187, "part 187", 3.5f), new Part(188, "part 188", 4.5f), new Part(189, "part 189", 5.5f),
        new Part(190, "part 190", 6.5f), new Part(191, "part 191", 7.5f), new Part(192, "part 192", 0.5f), new Part(193, "part 193", 1.5f), new Part(194, "part 194", 2.5f),
        new Part(195, "part 195", 3.5f), new Part(196, "part 196", 4.5f), new Part(197, "part 197", 5.5f), new Part(198, "part 198", 6.5f), new Part(199, "part 199", 7.5f),
        new Part(200, "part 200", 0.5f), new Part(201, "part 201", 1.5f), new Part(202, "part 202", 2.5f), new Part(203, "part 203", 3.5f), new Part(204, "part 204", 4.5f),
        new Part(205, "part 205", 5.5f), new Part(206, "part 206", 6.5f), new Part(207, "part 207", 7.5f), new Part(208, "part 208", 0.5f), new Part(209, "part 209", 1.5f),
        new Part(210, "part 210", 2.5f), new Part(211, "part 211", 3.5f), new Part(212, "part 212", 4.5f), new Part(213, "part 213", 5.5f), new Part(214, "part 214", 6.5f),
        new Part(215, "part 215", 7.5f), new Part(216, "part 216", 0.5f), new Part(217, "part 217", 1.5f), new Part(218, "part 218", 2.5f), new Part(219, "part 219", 3.5f),
        new Part(220, "part 220", 4.5f), new Part(221, "part 221", 5.5f), new Part(222, "part 222", 6.5f), new Part(223, "part 223", 7.5f), new Part(224, "part 224", 0.5f),
        new Part(225, "part 225", 1.5f), new Part(226, "part 226", 2.5f), new Part(227, "part 227", 3.5f), new Part(228, "part 228", 4.5f), new Part(229, "part 229", 5.5f),
        new Part(230, "part 230", 6.5f), new Part(231, "part 231", 7.5f), new Part(232, "part 232", 0.5f), new Part(233, "part 233", 1.5f), new Part(234, "part 234", 2.5f),
        new Part(235, "part 235", 3.5f), new Part(236, "part 236", 4.5f), new Part(237, "part 237", 5.5f), new Part(238, "part 238", 6.5f), new Part(239, "part 239", 7.5f),
        new Part(240, "part 240", 0.5f), new Part(241, "part 241", 1.5f), new Part(242, "part 242", 2.5f), new Part(243, "part 243", 3.5f), new Part(244, "part 244", 4.5f),
        new Part(245, "part 245", 5.5f), new Part(246, "part 246", 6.5f), new Part(247, "part 247", 7.5f), new Part(248, "part 248", 0.5f), new Part(249, "part 249", 1.5f),
        new Part(250, "part 250", 2.5f), new Part(251, "part 251", 3.5f), new Part(252, "part 252", 4.5f), new Part(253, "part 253", 5.5f), new Part(254, "part 254", 6.5f),
        new Part(255, "part 255", 7.5f), new Part(256, "part 256", 0.5f), new Part(257, "part 257", 1.5f), new Part(258, "part 258", 2.5f), new Part(259, "part 259", 3.5f),
        new Part(260, "part 260", 4.5f), new Part(261, "part 261", 5.5f), new Part(262, "part 262", 6.5f), new Part(263, "part 263", 7.5f), new Part(264, "part 264", 0.5f),
        new Part(int.MaxValue / 2, "the last", 0.25f),
    ];

    const string Sixteen = "0123\t\"é日\0?\\x";
    const string K = $"{Sixteen}{Sixteen}{Sixteen}{Sixteen}{Sixteen}{Sixteen}{Sixteen}{Sixteen}";
    const string K8 = $"{K}{K}{K}{K}{K}{K}{K}{K}";
    const string K64 = $"{K8}{K8}{K8}{K8}{K8}{K8}{K8}{K8}";
    const string K512 = $"{K64}{K64}{K64}{K64}{K64}{K64}{K64}{K64}";

    static void Texts()
    {
        List<string> texts = [K, K8, K64, K512, $"{K64}{1}"];
        foreach (var text in texts)
        {
            var bytes = text.Utf8();
            Console.WriteLine($"{bytes.Count} bytes, {text.Chars().Count} characters, {bytes.Sum(one => (int)one)}, {bytes[bytes.Count - 1]}, {text.StartsWith(K)} {text == K64}");
        }
    }

    static int Next()
    {
        calls++;
        return calls * 1000;
    }

    static List<int> WithTheOld(List<int> given, bool isLong)
    {
        var xs = given;
        // What stands in it before is read to the end.
        xs = [
            0, 7, 14, 21, 28, 35, 42, 49, 56, 63, 70, 77, 84, 91, 98, 105, 112, 119, 126, 133,
            140, 147, 154, 161, 168, 175, 182, 189, 196, 203, 210, 217, 224, 231, 238, 245, 252, 259, 266, 273,
            280, 287, 294, 301, 308, 315, 322, 329, 336, 343, 350, 357, 364, 371, 378, 385, 392, 399, 406, 413,
            420, 427, 434, 441, 448, 455, 462, 469, 476, 483, 490, 497, 504, 511, 518, 525, 532, 539, 546, 553,
            560, 567, 574, 581, 588, 595, 602, 609, 616, 623, 630, 637, 644, 651, 658, 665, 672, 679, 686, 693,
            700, 707, 714, 721, 728, 735, 742, 749, 756, 763, 770, 777, 784, 791, 798, 805, 812, 819, 826, 833,
            840, 847, 854, 861, 868, 875, 882, 889, 896, 903, 910, 917, 924, 931, 938, 945, 952, 959, 966, 973,
            980, 987, 994, 1, 8, 15, 22, 29, 36, 43, 50, 57, 64, 71, 78, 85, 92, 99, 106, 113,
            120, 127, 134, 141, 148, 155, 162, 169, 176, 183, 190, 197, 204, 211, 218, 225, 232, 239, 246, 253,
            260, 267, 274, 281, 288, 295, 302, 309, 316, 323, 330, 337, 344, 351, 358, 365, 372, 379, 386, 393,
            400, 407, 414, 421, 428, 435, 442, 449, 456, 463, 470, 477, 484, 491, 498, 505, 512, 519, 526, 533,
            540, 547, 554, 561, 568, 575, 582, 589, 596, 603, 610, 617, 624, 631, 638, 645, 652, 659, 666, 673,
            680, 687, 694, 701, 708, 715, 722, 729, 736, 743, 750, 757, 764, 771, 778, 785, 792, 799, 806, 813,
            820, 827, 834, 841, 848, 855, 862, 869, 876, 883, 890, 897, 904, 911, 918, 925, 932, 939, 946, 953,
            xs.Count, xs[0], xs[1], Next(), isLong ? xs[1] : 0, Next(), xs.Count + xs[0],
        ];
        return xs;
    }

    static void Main()
    {
        Texts();
        Console.WriteLine($"{parts.Count} parts, {parts.Sum(part => part.Id)}, {parts.Sum(part => part.Size)}, {parts[255]} {parts[256]} {parts[257]} {parts[parts.Count - 1]}");
        List<int> two = [7, 8];
        var xs = WithTheOld(two, true);
        Console.WriteLine($"{xs.Count} numbers, {xs.Sum(x => x)}, {xs[254]} {xs[255]} {xs[256]}, [{xs.Skip(279).Select(x => $"{x}").Join(", ")}]");
        xs.Add(1);
        Console.WriteLine($"{xs.Count} {two.Count} {calls} {WithTheOld(xs, false).Skip(280).Select(x => $"{x}").Join(", ")}");
    }
}
