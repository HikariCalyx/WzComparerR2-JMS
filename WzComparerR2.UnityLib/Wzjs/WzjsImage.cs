using System;
using System.Collections.Generic;
using System.Text;

namespace WzComparerR2.UnityLib.Wzjs
{
    /// <summary>
    /// WZJS v4/v5/v6 解碼器（逆向定案）。
    /// <para>輸入：MonoBehaviour raw payload bytes；輸出：<see cref="WzjsNode"/> 節點樹。</para>
    /// <para>
    /// 檔案佈局（全部 little-endian）：
    /// [0..4) nodeCount u32；[4..8) 常數 8；[8..144) 12 個 section 描述
    /// （各 count u32 + offset u32）、[144..148) magic "WZJS"、[148..152) version（4/5/6）、
    /// [152..) 節點記錄 nodeCount × 32 bytes，之後是各 section 資料、child order table
    /// 與字串池 A/B/C（所有 offset 一律以 magic 位置 144 為基準）。
    /// </para>
    /// <para>
    /// ごく初期の Classic beta は version 4、v3.0.1 以降は version 6 ですが、いずれも
    /// フィールド配置は version 5 と同一で、バージョン番号だけが異なります。
    /// </para>
    /// <para>
    /// section slot：slot0 = child order table（u32 陣列）、slot1 = type 3 的 u8、
    /// slot3 = type 5 的 u16、slot4 = type 6 的 i32、slot5 = type 7 的 i64、
    /// slot6 = type 8 的 8 bytes/筆（2×f32）、slot7 = type 14 的 8 bytes/筆、
    /// slot8 = type 9 的 f64；slot 2/9/10/11 全部樣本皆為空。
    /// </para>
    /// <para>
    /// header 尾段（idx26..35）：idx26..28 字串池 A（節點名稱）、idx29..31 池 B（節點路徑）、
    /// idx32..34 池 C（type 12 字串值）、idx35 = payload 總長 - 144。
    /// 字串池 = 「資料 blob + (count+1) 筆 u32 offset 表」，第 i 字串 = blob[off[i]..off[i+1]]。
    /// </para>
    /// <para>
    /// 節點記錄（32 bytes = 8 × i32）：f0 type tag、f1 名稱 index（池 A）、
    /// f2 值（section index / inline int / 池 C index / -1）、
    /// f3 子節點 node index 連續區間起點、f4 子節點數量、f5 父節點 index（-1 = 根）、
    /// f6 路徑 index（池 B）、f7 child order table 起點。
    /// 子節點 index 佔連續區間 [f3, f3+f4)，child order table 給出顯示順序。
    /// </para>
    /// </summary>
    public static class WzjsImage
    {
        public const int TypeSubTree = 2;
        public const int TypeUol = 12;
        public const int TypeCanvas = 18;
        public const int TypeCanvasLinked = 19;

        /// <summary>magic 在 payload 內的固定位置。</summary>
        public const int MagicOffset = 144;

        /// <summary>header u32 數。</summary>
        public const int HeaderU32Count = 36;

        /// <summary>節點記錄大小。</summary>
        public const int RecordSize = 32;

        private const int MaxPoolStringCount = 1000000;

        public static bool IsCanvasTag(int typeTag)
        {
            return typeTag == TypeCanvas || typeTag == TypeCanvasLinked;
        }

        /// <summary>解析整個 payload，回傳根節點（整棵樹）。</summary>
        public static WzjsNode Parse(byte[] data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }
            if (data.Length < 152)
            {
                throw new WzjsException("データが短すぎます：" + data.Length + " bytes（最低 152 必要）");
            }
            if (!BytesEqual(data, MagicOffset, "WZJS"))
            {
                throw new WzjsException(string.Format(
                    "magic が一致しません：offset 144 は {0} です（WZJS が必要）",
                    Encoding.ASCII.GetString(data, MagicOffset, 4)));
            }
            uint version = U32At(data, 148);
            // v4（Classic beta）、v5、v6（v3.0.1 起）皆共用同一套佈局，只有版本號不同。
            if (version < 4 || version > 6)
            {
                throw new WzjsException("サポートされていない version です: " + version);
            }

            uint[] header = new uint[HeaderU32Count];
            for (int i = 0; i < header.Length; i++)
            {
                header[i] = U32At(data, i * 4);
            }
            if (header[1] != 8)
            {
                throw new WzjsException(string.Format(
                    "header idx1 の定数が不正です: {0}（8 が必要）", header[1]));
            }
            long nodeCountLong = header[0];
            if (nodeCountLong == 0)
            {
                throw new WzjsException("nodeCount を 0 にすることはできません");
            }
            long recordBytes = nodeCountLong * RecordSize;
            if (recordBytes > data.Length - 152)
            {
                throw new WzjsException(string.Format(
                    "データが途中で切れています：{0} bytes @ 152 が必要ですが、ファイルは {1} bytes しかありません", recordBytes, data.Length));
            }
            int nodeCount = (int)nodeCountLong;

            // 12 個 section slot：(count, offset) = (idx2, idx3), (idx4, idx5), ...
            int[] sectionCounts = new int[12];
            long[] sectionOffsets = new long[12];
            for (int slot = 0; slot < 12; slot++)
            {
                long count = header[2 + slot * 2];
                if (count > data.Length)
                {
                    throw new WzjsException(string.Format(
                        "slot{0} の count が不正です: {1}（payload {2} bytes）", slot, count, data.Length));
                }
                sectionCounts[slot] = (int)count;
                sectionOffsets[slot] = MagicOffset + (long)header[3 + slot * 2];
            }
            foreach (int slot in new[] { 2, 9, 10, 11 })
            {
                if (sectionCounts[slot] != 0)
                {
                    throw new WzjsException(string.Format(
                        "slot{0} は空であるべきですが count = {1} です", slot, sectionCounts[slot]));
                }
            }
            if ((long)header[35] + MagicOffset != data.Length)
            {
                throw new WzjsException(string.Format(
                    "payload の長さが一致しません：idx35={0} + 144 != {1}", header[35], data.Length));
            }

            int[] sectionEntrySizes = new int[12];
            sectionEntrySizes[0] = 4;
            sectionEntrySizes[1] = 1;
            sectionEntrySizes[3] = 2;
            sectionEntrySizes[4] = 4;
            sectionEntrySizes[5] = 8;
            sectionEntrySizes[6] = 8;
            sectionEntrySizes[7] = 8;
            sectionEntrySizes[8] = 8;
            for (int slot = 0; slot < 12; slot++)
            {
                if (sectionEntrySizes[slot] == 0 && sectionCounts[slot] != 0)
                {
                    throw new WzjsException(string.Format("slot{0} にデータがあってはいけません", slot));
                }
                long bytes = (long)sectionCounts[slot] * sectionEntrySizes[slot];
                long end = sectionOffsets[slot] + bytes;
                if (end > data.Length)
                {
                    throw new WzjsException(string.Format(
                        "データが途中で切れています：slot{0} は {1} bytes @ {2} が必要ですが、ファイルは {3} bytes しかありません",
                        slot, bytes, sectionOffsets[slot], data.Length));
                }
            }

            // ── 字串池 ──
            string[] poolA = ReadPool(data, header[26], header[27], header[28]);
            string[] poolB = ReadPool(data, header[29], header[30], header[31]);
            string[] poolC = ReadPool(data, header[32], header[33], header[34]);

            // ── child order table（slot0）──
            int[] childTable = new int[sectionCounts[0]];
            for (int i = 0; i < childTable.Length; i++)
            {
                childTable[i] = checked((int)U32At(data, checked((int)(sectionOffsets[0] + i * 4L))));
            }

            // ── 節點記錄 ──
            long recordStart = 152;
            Func<int, int, int> record = (node, field) =>
                I32At(data, checked((int)(recordStart + (long)node * RecordSize + field * 4L)));

            // ── 子節點 index 必須大於父節點（倒序組樹的前提），先驗證 ──
            for (int i = 0; i < nodeCount; i++)
            {
                int childCount = record(i, 4);
                if (childCount < 0)
                {
                    throw new WzjsException(string.Format("node {0} の childCount が負です: {1}", i, childCount));
                }
                if (childCount == 0)
                {
                    continue;
                }
                int tableStart = record(i, 7);
                if (tableStart < 0 || tableStart > childTable.Length - childCount)
                {
                    throw new WzjsException(string.Format(
                        "node {0} の child table [{1}..+{2}) が範囲外です（テーブル長 {3}）",
                        i, tableStart, childCount, childTable.Length));
                }
                for (int k = 0; k < childCount; k++)
                {
                    int child = childTable[tableStart + k];
                    if (child < 0 || child >= nodeCount)
                    {
                        throw new WzjsException(string.Format(
                            "node {0} の子ノード index {1} が範囲外です（全 {2} 件）", i, child, nodeCount));
                    }
                    if (child <= i)
                    {
                        throw new WzjsException(string.Format(
                            "node {0} の子ノード index {1} が親ノード以下です", i, child));
                    }
                    if (record(child, 5) != i)
                    {
                        throw new WzjsException(string.Format(
                            "node {0} は子ノード {1} を宣言していますが、その parent={2} です", i, child, record(child, 5)));
                    }
                }
            }

            // ── 倒序組樹（子節點 index 一定大於父節點，倒序處理時子樹已完成）──
            WzjsNode[] built = new WzjsNode[nodeCount];
            for (int i = nodeCount - 1; i >= 0; i--)
            {
                int typeTag = record(i, 0);
                int valueIndex = record(i, 2);
                int childCount = record(i, 4);
                int pathIndex = record(i, 6);
                int tableStart = record(i, 7);

                int nameIndex = record(i, 1);
                if (nameIndex < 0 || nameIndex >= poolA.Length)
                {
                    throw new WzjsException(string.Format(
                        "node {0} の名前 index {1} が範囲外です（pool A は {2} 件）", i, nameIndex, poolA.Length));
                }
                string name = poolA[nameIndex];

                string path = null;
                if (pathIndex >= 0)
                {
                    if (pathIndex >= poolB.Length)
                    {
                        throw new WzjsException(string.Format(
                            "node {0} のパス index {1} が範囲外です（pool B は {2} 件）", i, pathIndex, poolB.Length));
                    }
                    path = poolB[pathIndex];
                }

                WzjsValue value = DecodeValue(
                    data, typeTag, valueIndex, i, sectionCounts, sectionOffsets, poolC);

                WzjsNode[] children = new WzjsNode[childCount];
                for (int k = 0; k < childCount; k++)
                {
                    int child = childTable[tableStart + k];
                    WzjsNode childNode = built[child];
                    if (childNode == null)
                    {
                        throw new WzjsException("node " + child + " が重複して参照されています");
                    }
                    built[child] = null;
                    children[k] = childNode;
                }

                built[i] = new WzjsNode(name, value, path, children, typeTag);
            }

            if (record(0, 5) != -1)
            {
                throw new WzjsException("node 0 はルートノードではありません（parent != -1）");
            }
            for (int i = 1; i < nodeCount; i++)
            {
                if (built[i] != null)
                {
                    throw new WzjsException("node 0 に接続されていないノードが存在します");
                }
            }
            if (built[0] == null)
            {
                throw new WzjsException("ルートノードがありません");
            }
            return built[0];
        }

        private static WzjsValue DecodeValue(
            byte[] data, int typeTag, int valueIndex, int nodeIndex,
            int[] sectionCounts, long[] sectionOffsets, string[] poolC)
        {
            switch (typeTag)
            {
                case TypeSubTree:
                    return WzjsValue.SubTree;

                case TypeCanvas:
                case TypeCanvasLinked:
                    return WzjsValue.Canvas;

                case 3:
                    return WzjsValue.FromU8(ReadU8(data, sectionCounts[1], sectionOffsets[1], valueIndex));

                case 5:
                    return WzjsValue.FromU16(ReadU16(data, sectionCounts[3], sectionOffsets[3], valueIndex));

                case 6:
                    return WzjsValue.FromInt(unchecked((int)ReadU32(
                        data, sectionCounts[4], sectionOffsets[4], valueIndex)));

                case 7:
                {
                    uint lo;
                    uint hi;
                    ReadPair(data, sectionCounts[5], sectionOffsets[5], valueIndex, out lo, out hi);
                    return WzjsValue.FromLong(unchecked((long)(((ulong)hi << 32) | lo)));
                }

                case 8:
                {
                    uint a;
                    uint b;
                    ReadPair(data, sectionCounts[6], sectionOffsets[6], valueIndex, out a, out b);
                    // 格式層無法區分 2×f32 與 2×i32（同一屬性名兩種寫法都存在）。
                    // 啟發式：任一半字是 denormal（指數全 0 且非零）→ 整對視為 int bits；
                    // 真實遊戲資料不會出現 denormal float。全量普查：2003 筆中僅 8 筆 int。
                    bool denormal = IsDenormal(a) || IsDenormal(b);
                    return denormal
                        ? WzjsValue.FromInt2(unchecked((int)a), unchecked((int)b))
                        : WzjsValue.FromFloat2(BitConverter.ToSingle(BitConverter.GetBytes(a), 0),
                            BitConverter.ToSingle(BitConverter.GetBytes(b), 0));
                }

                case 9:
                {
                    uint lo;
                    uint hi;
                    ReadPair(data, sectionCounts[8], sectionOffsets[8], valueIndex, out lo, out hi);
                    return WzjsValue.FromDouble(BitConverter.Int64BitsToDouble(
                        unchecked((long)(((ulong)hi << 32) | lo))));
                }

                case 11:
                    return WzjsValue.FromString(ReadPoolString(poolC, valueIndex, nodeIndex));

                case TypeUol:
                    return WzjsValue.FromUol(ReadPoolString(poolC, valueIndex, nodeIndex));

                case 14:
                {
                    uint x;
                    uint y;
                    ReadPair(data, sectionCounts[7], sectionOffsets[7], valueIndex, out x, out y);
                    return WzjsValue.FromVector(
                        BitConverter.ToSingle(BitConverter.GetBytes(x), 0),
                        BitConverter.ToSingle(BitConverter.GetBytes(y), 0));
                }

                default:
                    throw new WzjsException(string.Format(
                        "未知の type tag: {0}（node {1}）", typeTag, nodeIndex));
            }
        }

        private static bool IsDenormal(uint bits)
        {
            return bits != 0 && (bits & 0x7F800000) == 0;
        }

        private static string ReadPoolString(string[] pool, int index, int nodeIndex)
        {
            if (index < 0 || index >= pool.Length)
            {
                throw new WzjsException(string.Format(
                    "node {0} の pool C index {1} が範囲外です（pool C は {2} 件）", nodeIndex, index, pool.Length));
            }
            return pool[index];
        }

        private static byte ReadU8(byte[] data, int count, long offset, int index)
        {
            if (index < 0 || index >= count)
            {
                throw new WzjsException(string.Format("slot1 index {0} が範囲外です（count {1}）", index, count));
            }
            int position = checked((int)(offset + index));
            if (position >= data.Length)
            {
                throw new WzjsException("データが途中で切れています：slot1");
            }
            return data[position];
        }

        private static ushort ReadU16(byte[] data, int count, long offset, int index)
        {
            if (index < 0 || index >= count)
            {
                throw new WzjsException(string.Format("slot3 index {0} が範囲外です（count {1}）", index, count));
            }
            int position = checked((int)(offset + (long)index * 2));
            if (position < 0 || position > data.Length - 2)
            {
                throw new WzjsException("データが途中で切れています：slot3");
            }
            return (ushort)(data[position] | (data[position + 1] << 8));
        }

        private static uint ReadU32(byte[] data, int count, long offset, int index)
        {
            if (index < 0 || index >= count)
            {
                throw new WzjsException(string.Format("section index {0} が範囲外です（count {1}）", index, count));
            }
            int position = checked((int)(offset + (long)index * 4));
            if (position < 0 || position > data.Length - 4)
            {
                throw new WzjsException("データが途中で切れています：section");
            }
            return U32At(data, position);
        }

        private static void ReadPair(
            byte[] data, int count, long offset, int index, out uint first, out uint second)
        {
            if (index < 0 || index >= count)
            {
                throw new WzjsException(string.Format("section pair index {0} が範囲外です（count {1}）", index, count));
            }
            int position = checked((int)(offset + (long)index * 8));
            if (position < 0 || position > data.Length - 8)
            {
                throw new WzjsException("データが途中で切れています：section pair");
            }
            first = U32At(data, position);
            second = U32At(data, position + 4);
        }

        /// <summary>字串池：blob + (count+1) 筆 offset 表。</summary>
        private static string[] ReadPool(byte[] data, uint count, uint blobOffset, uint tableOffset)
        {
            if (count > MaxPoolStringCount)
            {
                throw new WzjsException(string.Format(
                    "文字列プールの count が大きすぎます: {0}（payload {1} bytes）", count, data.Length));
            }
            long offsetsCount = (long)count + 1;
            long tableBytes = offsetsCount * 4;
            long blobPosition = MagicOffset + (long)blobOffset;
            long tablePosition = MagicOffset + (long)tableOffset;
            long tableEnd = tablePosition + tableBytes;
            if (blobPosition > data.Length || tableEnd > data.Length)
            {
                throw new WzjsException("文字列プールが範囲外です");
            }

            long[] offsets = new long[offsetsCount];
            for (int i = 0; i < offsets.Length; i++)
            {
                offsets[i] = U32At(data, checked((int)(tablePosition + i * 4L)));
            }

            string[] output = new string[count];
            for (int i = 0; i < output.Length; i++)
            {
                long start = offsets[i];
                long end = offsets[i + 1];
                if (start > end)
                {
                    throw new WzjsException(string.Format("文字列プールの offset が逆順です: {0} > {1}", start, end));
                }
                long absoluteStart = blobPosition + start;
                long absoluteEnd = blobPosition + end;
                if (absoluteEnd > data.Length)
                {
                    throw new WzjsException("文字列プール blob が範囲外です");
                }
                output[i] = Encoding.UTF8.GetString(
                    data, checked((int)absoluteStart), checked((int)(absoluteEnd - absoluteStart)));
            }
            return output;
        }

        private static uint U32At(byte[] data, int position)
        {
            if (position < 0 || position > data.Length - 4)
            {
                throw new WzjsException("データが途中で切れています：u32 @ " + position);
            }
            return (uint)(data[position]
                | (data[position + 1] << 8)
                | (data[position + 2] << 16)
                | (data[position + 3] << 24));
        }

        private static int I32At(byte[] data, int position)
        {
            return unchecked((int)U32At(data, position));
        }

        private static bool BytesEqual(byte[] data, int position, string ascii)
        {
            if (position < 0 || position > data.Length - ascii.Length)
            {
                return false;
            }
            for (int i = 0; i < ascii.Length; i++)
            {
                if (data[position + i] != (byte)ascii[i])
                {
                    return false;
                }
            }
            return true;
        }
    }
}
