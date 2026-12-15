// A small AC-3 encoder, only to make test streams that use what Windows' own encoder does not: 3/2 with LFE, coupling
// (with band structure, coordinate reuse, phase flags in 2/0), block switching, delta bit allocation, D25 and D45
// exponents. Windows' decoder then gives the reference. It is no good encoder: fixed choices, no psychoacoustics
// beyond the standard's bit allocation, no dither (dithflag 0, so the reference has no random part).
// Its analysis transform is the transpose of Ac3Decoder's synthesis; the bit allocation is Ac3Decoder's own.
using Imostra.Media.Mts;

static partial class Program
{
    // encode51 <in.wav 6ch L R C LFE Ls Rs> <out.ac3>  -> 3/2 + LFE, 448 kbps
    // encode20 <in.wav 2ch> <out.ac3>                  -> 2/0 with coupling, phase flags, rematrixing, 192 kbps
    static void EncodeOwn(string wav, string outPath, bool five)
    {
        var (rate, ch, raw) = ReadWav(wav);
        if (rate != 48000) throw new Exception("48 kHz only");
        int n = raw.Length / (2 * ch);
        var input = new float[ch][];
        for (int c = 0; c < ch; c++)
        {
            input[c] = new float[n + 2048];
            for (int i = 0; i < n; i++) input[c][i] = BitConverter.ToInt16(raw, (i * ch + c) * 2) / 32768f;
        }
        var e = new OwnEncoder(five);
        // A/52 order: 3/2 is L C R Ls Rs (+ LFE); the WAV is L R C LFE Ls Rs.
        float[][] fbw = five ? [input[0], input[2], input[1], input[4], input[5]] : [input[0], input[1]];
        float[]? lfe = five ? input[3] : null;
        using var o = File.Create(outPath);
        int frames = (n + 1535) / 1536;
        for (int f = 0; f < frames; f++) o.Write(e.Frame(fbw, lfe, f));
        Console.WriteLine($"{wav} -> {outPath}: {frames} frames");
    }

    sealed class OwnEncoder
    {
        readonly bool five;
        // AC3ENC_NOCPL / NOSHORT / NODELTA / D15 / NOREMAT turn the features off one by one (to find what a decoder
        // does not take).
        static readonly bool UseCpl = Environment.GetEnvironmentVariable("AC3ENC_NOCPL") == null,
            UseShort = Environment.GetEnvironmentVariable("AC3ENC_NOSHORT") == null,
            UseDelta = Environment.GetEnvironmentVariable("AC3ENC_NODELTA") == null,
            OnlyD15 = Environment.GetEnvironmentVariable("AC3ENC_D15") != null,
            UseRemat = Environment.GetEnvironmentVariable("AC3ENC_NOREMAT") == null;
        readonly int acmod, nfch, frameBytes;
        readonly bool lfeon;
        readonly bool[] chincpl;
        readonly int cplbegf, cplendf, cplstrt, cplend;
        readonly bool[] bndstrc;        // per sub-band 1..: merged with the one before
        readonly int ncplbnd;
        readonly Ac3Decoder synth = new();
        readonly float[,] longBasis, shortBasis;   // [k, n]: 2 x synthesis of coefficient k
        readonly float longScale, shortScale;

        public OwnEncoder(bool five)
        {
            this.five = five;
            acmod = five ? 7 : 2;
            nfch = five ? 5 : 2;
            lfeon = five;
            frameBytes = five ? 448 * 4 : 192 * 4;
            chincpl = !UseCpl ? new bool[five ? 5 : 2] : five ? [true, false, true, false, false] : [true, true];
            cplbegf = five ? 8 : 3;
            cplendf = five ? 15 : 12;
            cplstrt = 37 + 12 * cplbegf;
            cplend = 37 + 12 * (cplendf + 3);
            int nsub = 3 + cplendf - cplbegf;
            bndstrc = new bool[nsub];
            for (int s = 1; s < nsub; s++) bndstrc[s] = s % 3 == 2;     // some sub-bands merged
            ncplbnd = bndstrc.Count(b => !b);
            (longBasis, longScale) = Basis(false);
            (shortBasis, shortScale) = Basis(true);
        }

        (float[,], float) Basis(bool shortBlocks)
        {
            var m = new float[256, 512];
            var x = new float[256];
            double norm = 0;
            for (int k = 0; k < 256; k++)
            {
                Array.Clear(x); x[k] = 1;
                var o = synth.Synthesize(x, shortBlocks);
                for (int i = 0; i < 512; i++) { m[k, i] = 2 * o[i]; norm += 4.0 * o[i] * o[i]; }
            }
            return (m, (float)(256 / norm));
        }

        float[] Analyze(float[] s, int at, bool shortBlocks)
        {
            var m = shortBlocks ? shortBasis : longBasis;
            float scale = shortBlocks ? shortScale : longScale;
            var x = new float[256];
            for (int k = 0; k < 256; k++)
            {
                double sum = 0;
                for (int i = 0; i < 512; i++) sum += m[k, i] * s[at + i];
                x[k] = (float)(sum * scale);
            }
            return x;
        }

        // Ls (index 3) switches to short blocks in blocks 1 and 4 of 3/2; R (index 1) in block 2 of 2/0.
        bool Short(int ch, int blk) => UseShort && five ? ch == 3 && (blk == 1 || blk == 4) : ch == 1 && blk == 2;

        public byte[] Frame(float[][] fbw, float[]? lfe, int f)
        {
            // Coefficients per block and channel (5 = LFE, 6 = coupling).
            var coef = new float[6][][];
            for (int b = 0; b < 6; b++)
            {
                coef[b] = new float[7][];
                int at = f * 1536 + 256 * b;
                for (int c = 0; c < nfch; c++) coef[b][c] = Analyze(fbw[c], at, Short(c, b));
                if (lfe != null)
                {
                    coef[b][5] = Analyze(lfe, at, false);
                    Array.Clear(coef[b][5], 7, 249);
                }
                var cpl = coef[b][6] = new float[256];
                for (int c = 0; c < nfch; c++)
                    if (chincpl[c]) for (int k = cplstrt; k < cplend; k++) cpl[k] += coef[b][c][k] * 0.5f;
                // Rematrixing in 2/0: sum and difference below coupling (all four bands flagged).
                if (!five && UseRemat)
                    for (int k = 13; k < (UseCpl ? cplstrt : 253); k++)
                    {
                        float l = coef[b][0][k], r = coef[b][1][k];
                        coef[b][0][k] = (l + r) / 2; coef[b][1][k] = (l - r) / 2;
                    }
            }

            // Exponent strategies: new in blocks 0 and 3, reused between. D15 / D25 / D45 by channel.
            int[] strategy = OnlyD15 ? [1, 1, 1, 1, 1] : five ? [1, 2, 3, 1, 2] : [1, 2];
            int cplStrategy = OnlyD15 ? 1 : 2;
            var exps = new int[6][][];
            int[] endmant = new int[7];
            for (int c = 0; c < nfch; c++) endmant[c] = chincpl[c] ? cplstrt : 253;
            endmant[5] = 7;
            for (int b = 0; b < 6; b++)
            {
                exps[b] = new int[7][];
                if (b != 0 && b != 3) { for (int c = 0; c < 7; c++) exps[b][c] = exps[b - 1][c]; continue; }
                for (int c = 0; c < 7; c++)
                {
                    if (c == 6 && !UseCpl) continue;
                    if (c >= nfch && c < 5) continue;
                    if (c == 5 && !lfeon) continue;
                    int start = c == 6 ? cplstrt : 0, end = c == 6 ? cplend : endmant[c];
                    int grp = c == 6 ? 1 << (cplStrategy - 1) : c == 5 ? 1 : 1 << (strategy[c] - 1);
                    exps[b][c] = Exponents(coef, b, c, start, end, grp, c == 6);
                }
            }

            // Bit allocation and packing; the coarse SNR offset is the largest that fits.
            for (int csnr = 63; csnr >= 0; csnr--)
            {
                var bits = Pack(coef, exps, endmant, strategy, cplStrategy, csnr);
                if (bits != null) return bits;
            }
            throw new Exception("frame does not fit");
        }

        // Exponents shared by the blocks from b on that reuse them: the smallest per bin, grouped, with steps of at most
        // 2 between groups; the first (absolute) at most 15.
        int[] Exponents(float[][][] coef, int b, int c, int start, int end, int grp, bool cpl)
        {
            var e = new int[256 + 48];
            Array.Fill(e, 24);
            for (int bb = b; bb < b + 3; bb++)
                for (int k = start; k < end; k++)
                {
                    float v = Math.Abs(coef[bb][c][k]);
                    int x = v <= 0 ? 24 : Math.Clamp((int)Math.Floor(-Math.Log2(v)), 0, 24);
                    while (x > 0 && v * MathF.Pow(2, x) >= 1) x--;
                    e[k] = Math.Min(e[k], x);
                }
            int first = cpl ? start : 1;
            if (!cpl) e[0] = Math.Min(e[0], 15);
            // Groups of grp bins from first on.
            int ngroups = (end - first + grp - 1) / grp;
            var g = new int[ngroups];
            for (int i = 0; i < ngroups; i++)
            {
                g[i] = 24;
                for (int k = first + i * grp; k < first + (i + 1) * grp && k < end; k++) g[i] = Math.Min(g[i], e[k]);
            }
            // Steps of at most 2: lower exponents until both neighbours are within 2 (lower is always safe).
            int e0 = cpl ? 0 : Math.Min(e[0], 15);
            for (bool changed = true; changed;)
            {
                changed = false;
                if (!cpl && g[0] < e0 - 2) { e0 = g[0] + 2; changed = true; }
                if (!cpl && g[0] > e0 + 2) { g[0] = e0 + 2; changed = true; }
                for (int i = 1; i < ngroups; i++)
                {
                    if (g[i] > g[i - 1] + 2) { g[i] = g[i - 1] + 2; changed = true; }
                    if (g[i] < g[i - 1] - 2) { g[i - 1] = g[i] + 2; changed = true; }
                }
            }
            int reference = cpl ? Math.Min(g[0] & ~1, 30) : e0;
            if (!cpl) e[0] = e0;
            var r = new int[256 + 48];
            if (!cpl) r[0] = e[0];
            for (int i = 0; i < ngroups; i++)
                for (int k = 0; k < grp; k++) r[first + i * grp + k] = g[i];
            r[255 + 48] = reference;    // the coupling channel's reference, kept at the end
            return r;
        }

        sealed class Writer
        {
            public readonly List<(int n, int v)> Items = [];
            public int Bits;
            public int Add(int n, int v) { Items.Add((n, v)); Bits += n; return Items.Count - 1; }
            public void Set(int i, int v) => Items[i] = (Items[i].n, v);
        }

        static readonly byte[] DeltOffst = [10, 5], DeltLen = [3, 4], DeltBa = [6, 1];
        static readonly byte[] CplDeltOffst = [2], CplDeltLen = [2], CplDeltBa = [5];

        byte[]? Pack(float[][][] coef, int[][][] exps, int[] endmant, int[] strategy, int cplStrategy, int csnr)
        {
            var w = new Writer();
            w.Add(16, 0x0B77); w.Add(16, 0);
            w.Add(2, 0); w.Add(6, five ? 30 : 20);                      // 48 kHz; 448 or 192 kbps
            w.Add(5, Environment.GetEnvironmentVariable("AC3ENC_BSID") is { } bsid ? int.Parse(bsid) : 8); w.Add(3, 0); w.Add(3, acmod);
            if ((acmod & 1) != 0 && acmod != 1) w.Add(2, 0);           // cmixlev
            if ((acmod & 4) != 0) w.Add(2, 0);                         // surmixlev
            if (acmod == 2) w.Add(2, 0);                               // dsurmod
            w.Add(1, lfeon ? 1 : 0);
            w.Add(5, 31);                                               // dialnorm
            // AC3ENC_COMPR: a compr byte (hex), as Windows' encoder and cameras write it (E2).
            if (Environment.GetEnvironmentVariable("AC3ENC_COMPR") is { } compr) { w.Add(1, 1); w.Add(8, Convert.ToInt32(compr, 16)); }
            else w.Add(1, 0);
            w.Add(1, 0); w.Add(1, 0);                                   // langcod, audprodi
            w.Add(1, 0); w.Add(1, 1); w.Add(1, 0); w.Add(1, 0); w.Add(1, 0);

            const int fsnr = 4, fgaincod = 4;
            int snroffset = (((csnr - 15) << 4) + fsnr) << 2;
            var cplco = new (int e, int m)[5, 18];
            var phs = new bool[18];
            for (int b = 0; b < 6; b++)
            {
                bool newExp = b == 0 || b == 3;
                for (int c = 0; c < nfch; c++) w.Add(1, Short(c, b) ? 1 : 0);
                for (int c = 0; c < nfch; c++) w.Add(1, 0);                // no dither
                // AC3ENC_DYNRNG: a dynrng byte (hex) in every block.
                if (Environment.GetEnvironmentVariable("AC3ENC_DYNRNG") is { } dyn) { w.Add(1, 1); w.Add(8, Convert.ToInt32(dyn, 16)); }
                else w.Add(1, 0);                                           // dynrnge
                // Coupling strategy.
                w.Add(1, b == 0 ? 1 : 0);
                if (b == 0 && !UseCpl) w.Add(1, 0);
                if (b == 0 && UseCpl)
                {
                    w.Add(1, 1);
                    for (int c = 0; c < nfch; c++) w.Add(1, chincpl[c] ? 1 : 0);
                    if (acmod == 2) w.Add(1, 1);                            // phsflginu
                    w.Add(4, cplbegf); w.Add(4, cplendf);
                    for (int s = 1; s < bndstrc.Length; s++) w.Add(1, bndstrc[s] ? 1 : 0);
                }
                // Coupling coordinates: new in blocks 0 and 3.
                bool newCo = b == 0 || b == 3;
                for (int c = 0; c < nfch; c++)
                {
                    if (!chincpl[c]) continue;
                    w.Add(1, newCo ? 1 : 0);
                    if (!newCo) continue;
                    w.Add(2, 0);                                            // mstrcplco
                    int bnd = 0;
                    for (int s = 0; s < bndstrc.Length;)
                    {
                        int s2 = s + 1;
                        while (s2 < bndstrc.Length && bndstrc[s2]) s2++;
                        double ech = 0, ecp = 0;
                        for (int k = cplstrt + 12 * s; k < cplstrt + 12 * s2; k++)
                        {
                            ech += coef[b][c][k] * coef[b][c][k];
                            ecp += coef[b][6][k] * coef[b][6][k];
                        }
                        double ratio = ecp > 0 ? Math.Sqrt(ech / ecp) : 0;
                        if (acmod == 2 && c == 1)
                        {
                            // Phase flag: R anti-phase with the coupling channel in this band.
                            double cross = 0;
                            for (int k = cplstrt + 12 * s; k < cplstrt + 12 * s2; k++) cross += coef[b][c][k] * coef[b][6][k];
                            phs[bnd] = cross < 0;
                        }
                        cplco[c, bnd] = Coordinate(ratio);
                        w.Add(4, cplco[c, bnd].e); w.Add(4, cplco[c, bnd].m);
                        bnd++;
                        s = s2;
                    }
                }
                if (UseCpl && acmod == 2 && newCo) for (int bnd = 0; bnd < ncplbnd; bnd++) w.Add(1, phs[bnd] ? 1 : 0);
                // Rematrixing: four bands (cplbegf > 2), all on, sent in block 0 only.
                if (acmod == 2) { w.Add(1, b == 0 ? 1 : 0); if (b == 0) for (int i = 0; i < 4; i++) w.Add(1, UseRemat ? 1 : 0); }
                // Exponent strategies.
                if (UseCpl) w.Add(2, newExp ? cplStrategy : 0);
                for (int c = 0; c < nfch; c++) w.Add(2, newExp ? strategy[c] : 0);
                if (lfeon) w.Add(1, newExp ? 1 : 0);
                if (newExp) for (int c = 0; c < nfch; c++) if (!chincpl[c]) w.Add(6, 60);
                if (newExp)
                {
                    if (UseCpl) WriteExponents(w, exps[b][6], cplstrt, cplend, 1 << (cplStrategy - 1), true);
                    for (int c = 0; c < nfch; c++)
                    {
                        WriteExponents(w, exps[b][c], 0, endmant[c], 1 << (strategy[c] - 1), false);
                        w.Add(2, 0);                                        // gainrng
                    }
                    if (lfeon) WriteExponents(w, exps[b][5], 0, 7, 1, false);
                }
                // Bit allocation parameters (block 0 only).
                w.Add(1, b == 0 ? 1 : 0);
                if (b == 0) { w.Add(2, 2); w.Add(2, 1); w.Add(2, 1); w.Add(2, 2); w.Add(3, 7); }
                w.Add(1, b == 0 ? 1 : 0);
                if (b == 0)
                {
                    w.Add(6, csnr);
                    if (UseCpl) { w.Add(4, fsnr); w.Add(3, fgaincod); }      // coupling
                    for (int c = 0; c < nfch; c++) { w.Add(4, fsnr); w.Add(3, fgaincod); }
                    if (lfeon) { w.Add(4, fsnr); w.Add(3, fgaincod); }
                }
                if (UseCpl) { w.Add(1, b == 0 ? 1 : 0); if (b == 0) { w.Add(3, 2); w.Add(3, 3); } }     // cplleake
                // Delta bit allocation: block 0 sends it (for C or R, and the coupling channel), later blocks reuse it.
                int deltCh = UseDelta ? 1 : -1;
                w.Add(1, b == 0 && UseDelta ? 1 : 0);
                if (b == 0 && UseDelta)
                {
                    if (UseCpl) w.Add(2, 1);
                    for (int c = 0; c < nfch; c++) w.Add(2, c == deltCh ? 1 : 2);
                    if (UseCpl)
                    {
                        w.Add(3, CplDeltOffst.Length - 1);
                        for (int s = 0; s < CplDeltOffst.Length; s++) { w.Add(5, CplDeltOffst[s]); w.Add(4, CplDeltLen[s]); w.Add(3, CplDeltBa[s]); }
                    }
                    w.Add(3, DeltOffst.Length - 1);
                    for (int s = 0; s < DeltOffst.Length; s++) { w.Add(5, DeltOffst[s]); w.Add(4, DeltLen[s]); w.Add(3, DeltBa[s]); }
                }
                w.Add(1, 0);                                                // skiple

                // Mantissas, in the decoder's order.
                var groups = new Groups(w);
                bool gotCpl = false;
                for (int c = 0; c < nfch; c++)
                {
                    var bap = new int[256];
                    int[] dOff = c == deltCh ? [.. DeltOffst] : [], dLen = c == deltCh ? [.. DeltLen] : [], dBa = c == deltCh ? [.. DeltBa] : [];
                    Ac3Decoder.Allocate(exps[b][c], 0, endmant[c], 0, 0x13, 0x53, 0x4d8, 0x900, -0x800, 0x280, snroffset, 0, 0,
                        dOff.Length, dOff, dLen, dBa, bap);
                    for (int k = 0; k < endmant[c]; k++) groups.Put(bap[k], coef[b][c][k] * MathF.Pow(2, exps[b][c][k]));
                    if (chincpl[c] && !gotCpl)
                    {
                        gotCpl = true;
                        var cb = new int[256];
                        Ac3Decoder.Allocate(exps[b][6], cplstrt, cplend, 0, 0x13, 0x53, 0x4d8, 0x900, -0x800, 0x280, snroffset,
                            (2 << 8) + 768, (3 << 8) + 768, UseDelta ? CplDeltOffst.Length : 0, [.. CplDeltOffst], [.. CplDeltLen], [.. CplDeltBa], cb);
                        for (int k = cplstrt; k < cplend; k++) groups.Put(cb[k], coef[b][6][k] * MathF.Pow(2, exps[b][6][k]));
                    }
                }
                if (lfeon)
                {
                    var bap = new int[256];
                    Ac3Decoder.Allocate(exps[b][5], 0, 7, 0, 0x13, 0x53, 0x4d8, 0x900, -0x800, 0x280, snroffset, 0, 0, 0, [], [], [], bap);
                    for (int k = 0; k < 7; k++) groups.Put(bap[k], coef[b][5][k] * MathF.Pow(2, exps[b][5][k]));
                }
            }
            if (w.Bits > frameBytes * 8 - 16) return null;
            // Serialize; zero fill up to crc2.
            var bytes = new byte[frameBytes];
            int pos = 0;
            foreach (var (nb, v) in w.Items)
                for (int i = nb - 1; i >= 0; i--, pos++)
                    if (((v >> i) & 1) != 0) bytes[pos >> 3] |= (byte)(0x80 >> (pos & 7));
            Crcs(bytes);
            return bytes;
        }

        static (int e, int m) Coordinate(double ratio)
        {
            // cplco = value * 2^-e * 8, value (m + 16) / 32 for e < 15, m / 16 for e = 15.
            double t = ratio / 8;
            for (int e = 0; e < 15; e++)
            {
                double v = t * Math.Pow(2, e);
                if (v >= 0.5) return (e, Math.Clamp((int)Math.Round(v * 32 - 16), 0, 15));
            }
            return (15, Math.Clamp((int)Math.Round(t * Math.Pow(2, 15) * 16), 0, 15));
        }

        static void WriteExponents(Writer w, int[] e, int start, int end, int grp, bool cpl)
        {
            int ngrps, first;
            if (cpl) { ngrps = (end - start) / (3 * grp); first = start; }
            else
            {
                ngrps = grp == 1 ? (end - 1) / 3 : grp == 2 ? (end - 1 + 3) / 6 : (end - 1 + 9) / 12;
                if (end == 7) ngrps = 2;
                first = 1;
            }
            int prev = cpl ? e[255 + 48] : e[0];
            w.Add(4, cpl ? prev >> 1 : prev);
            for (int g = 0; g < ngrps; g++)
            {
                int code = 0;
                for (int j = 0; j < 3; j++)
                {
                    int bin = first + (g * 3 + j) * grp;
                    int value = bin < end ? e[bin] : prev;
                    int d = Math.Clamp(value - prev, -2, 2);
                    prev += d;
                    if (bin < end && prev != e[bin]) throw new Exception($"exponent step at {bin}");
                    code = code * 5 + d + 2;
                }
                w.Add(7, code);
            }
        }

        // Mantissa quantization, with the grouped kinds (bap 1, 2, 4) shared across the block's channels.
        sealed class Groups(Writer w)
        {
            // Open group per kind: its slot in the writer, how many values it has, the values (unfilled ones middle).
            readonly int[] slot = new int[5], count = new int[5];
            readonly int[][] values = [[], [1, 1, 1], [2, 2, 2], [], [5, 5]];
            static readonly int[] Levels = [0, 3, 5, 0, 11], Size = [0, 3, 3, 0, 2], CodeBits = [0, 5, 7, 0, 7];

            void Grouped(int bap, int q)
            {
                var v = values[bap];
                if (count[bap] == 0) { slot[bap] = w.Add(CodeBits[bap], 0); Array.Fill(v, Levels[bap] / 2); }
                v[count[bap]++] = q;
                int code = 0;
                foreach (int x in v) code = code * Levels[bap] + x;
                w.Set(slot[bap], code);
                if (count[bap] == Size[bap]) count[bap] = 0;
            }

            public void Put(int bap, float m)
            {
                switch (bap)
                {
                    case 0: break;
                    case 1: Grouped(1, Math.Clamp((int)Math.Round(m * 1.5f + 1), 0, 2)); break;
                    case 2: Grouped(2, Math.Clamp((int)Math.Round(m * 2.5f + 2), 0, 4)); break;
                    case 4: Grouped(4, Math.Clamp((int)Math.Round(m * 5.5f + 5), 0, 10)); break;
                    case 3: w.Add(3, Math.Clamp((int)Math.Round(m * 3.5f + 3), 0, 6)); break;
                    case 5: w.Add(4, Math.Clamp((int)Math.Round(m * 7.5f + 7), 0, 14)); break;
                    default:
                    {
                        int bits = bap <= 13 ? bap - 1 : bap == 14 ? 14 : 16;
                        int max = 1 << (bits - 1);
                        int q = Math.Clamp((int)Math.Round(m * max), -max, max - 1);
                        w.Add(bits, q & ((1 << bits) - 1));
                        break;
                    }
                }
            }
        }

        // crc1: the first 5/8 after the sync word leave a zero remainder; crc2: the rest does.
        static void Crcs(byte[] f)
        {
            int words = f.Length / 2;
            int five8 = ((words >> 1) + (words >> 3)) * 2;
            // The state after bytes 2..3 that makes the remainder over the first 5/8 zero, then the bytes giving it.
            int want = -1;
            for (int s = 0; s < 65536 && want < 0; s++)
            {
                int crc = s;
                for (int i = 4; i < five8; i++) crc = Step(crc, f[i]);
                if (crc == 0) want = s;
            }
            for (int x = 0; x < 65536; x++)
                if (Step(Step(0, (byte)(x >> 8)), (byte)x) == want) { f[2] = (byte)(x >> 8); f[3] = (byte)x; break; }
            int c2 = 0;
            for (int i = five8; i < f.Length - 2; i++) c2 = Step(c2, f[i]);
            f[^2] = (byte)(c2 >> 8); f[^1] = (byte)c2;
        }

        static int Step(int crc, byte b)
        {
            crc ^= b << 8;
            for (int k = 0; k < 8; k++) crc = (crc & 0x8000) != 0 ? ((crc << 1) ^ 0x8005) & 0xFFFF : (crc << 1) & 0xFFFF;
            return crc;
        }
    }
}
