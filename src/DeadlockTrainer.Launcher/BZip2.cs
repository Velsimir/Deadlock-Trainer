namespace DeadlockTrainer.Launcher;

public static class BZip2
{
    const long BlockMagic = 0x314159265359;
    const long EndMagic = 0x177245385090;
    const int GroupSize = 50;
    const int MaxCodeLength = 20;

    public static byte[] Decompress(byte[] data, int limit)
    {
        var input = new Bits(data);
        if (input.Read(8) != 'B' || input.Read(8) != 'Z' || input.Read(8) != 'h') throw Broken();
        var level = input.Read(8) - '0';
        if (level is < 1 or > 9) throw Broken();

        var output = new MemoryStream();
        while (true)
        {
            var magic = (long)input.Read(24) << 24 | (uint)input.Read(24);
            input.Read(16);
            input.Read(16);
            if (magic == EndMagic) return output.ToArray();
            if (magic != BlockMagic) throw Broken();
            Block(input, output, level * 100000, limit);
        }
    }

    static void Block(Bits input, MemoryStream output, int capacity, int limit)
    {
        if (input.Read(1) != 0) throw Broken();
        var origin = input.Read(24);

        var symbols = new List<byte>();
        var ranges = input.Read(16);
        for (var i = 0; i < 16; i++)
        {
            if ((ranges & 0x8000 >> i) == 0) continue;
            var range = input.Read(16);
            for (var j = 0; j < 16; j++)
                if ((range & 0x8000 >> j) != 0) symbols.Add((byte)(i * 16 + j));
        }
        if (symbols.Count == 0) throw Broken();

        var tableCount = input.Read(3);
        var selectorCount = input.Read(15);
        if (tableCount is < 2 or > 6 || selectorCount == 0) throw Broken();
        var order = Enumerable.Range(0, tableCount).ToList();
        var selectors = new int[selectorCount];
        for (var i = 0; i < selectorCount; i++)
        {
            var position = 0;
            while (input.Read(1) == 1)
                if (++position >= tableCount) throw Broken();
            var table = order[position];
            order.RemoveAt(position);
            order.Insert(0, table);
            selectors[i] = table;
        }

        var alphabet = symbols.Count + 2;
        var tables = new Codes[tableCount];
        for (var i = 0; i < tableCount; i++)
        {
            var lengths = new int[alphabet];
            var length = input.Read(5);
            for (var j = 0; j < alphabet; j++)
            {
                while (true)
                {
                    if (length is < 1 or > MaxCodeLength) throw Broken();
                    if (input.Read(1) == 0) break;
                    length += input.Read(1) == 0 ? 1 : -1;
                }
                lengths[j] = length;
            }
            tables[i] = new Codes(lengths);
        }

        var block = new byte[capacity];
        var counts = new int[256];
        var size = 0;
        var run = 0;
        var weight = 1;
        var end = alphabet - 1;
        for (var group = 0; ; group++)
        {
            if (group >= selectorCount) throw Broken();
            var codes = tables[selectors[group]];
            var finished = false;
            for (var i = 0; i < GroupSize; i++)
            {
                var symbol = codes.Next(input);
                if (symbol <= 1)
                {
                    if (weight > capacity) throw Broken();
                    run += weight << symbol;
                    weight <<= 1;
                    continue;
                }

                if (run > 0)
                {
                    if (size + run > capacity) throw Broken();
                    Array.Fill(block, symbols[0], size, run);
                    counts[symbols[0]] += run;
                    size += run;
                    run = 0;
                    weight = 1;
                }
                if (symbol == end)
                {
                    finished = true;
                    break;
                }

                if (size >= capacity) throw Broken();
                var value = symbols[symbol - 1];
                symbols.RemoveAt(symbol - 1);
                symbols.Insert(0, value);
                block[size++] = value;
                counts[value]++;
            }
            if (finished) break;
        }
        if (size == 0 || origin >= size) throw Broken();

        var starts = new int[256];
        for (int i = 1; i < 256; i++) starts[i] = starts[i - 1] + counts[i - 1];
        var next = new int[size];
        for (var i = 0; i < size; i++) next[starts[block[i]]++] = i;

        var at = next[origin];
        var last = -1;
        var same = 0;
        for (var i = 0; i < size; i++)
        {
            var value = block[at];
            at = next[at];
            if (same == 4)
            {
                for (var j = 0; j < value; j++) output.WriteByte((byte)last);
                same = 0;
                last = -1;
            }
            else
            {
                same = value == last ? same + 1 : 1;
                last = value;
                output.WriteByte(value);
            }
            if (output.Length > limit) throw Broken();
        }
    }

    static InvalidDataException Broken()
    {
        return new InvalidDataException(L.T("Архив bzip2 повреждён.", "The bzip2 archive is damaged."));
    }

    sealed class Bits(byte[] data)
    {
        long _position;

        public int Read(int count)
        {
            var value = 0;
            for (var i = 0; i < count; i++)
            {
                var index = (int)(_position >> 3);
                if (index >= data.Length) throw Broken();
                value = value << 1 | data[index] >> (int)(7 - (_position & 7)) & 1;
                _position++;
            }
            return value;
        }
    }

    sealed class Codes
    {
        readonly int[] _first = new int[MaxCodeLength + 2];
        readonly int[] _count = new int[MaxCodeLength + 2];
        readonly int[] _offset = new int[MaxCodeLength + 2];
        readonly int[] _symbols;

        public Codes(int[] lengths)
        {
            _symbols = Enumerable.Range(0, lengths.Length).OrderBy(i => lengths[i]).ThenBy(i => i).ToArray();
            foreach (var length in lengths) _count[length]++;
            for (var length = 1; length <= MaxCodeLength; length++)
            {
                _first[length + 1] = _first[length] + _count[length] << 1;
                _offset[length + 1] = _offset[length] + _count[length];
            }
        }

        public int Next(Bits input)
        {
            var code = 0;
            for (var length = 1; length <= MaxCodeLength; length++)
            {
                code = code << 1 | input.Read(1);
                var index = code - _first[length];
                if (index >= 0 && index < _count[length]) return _symbols[_offset[length] + index];
            }
            throw Broken();
        }
    }
}
