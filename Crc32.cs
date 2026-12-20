namespace SerialDebugger
{
    // CRC-32 (MPEG-2) over the command bytes, matching the FPGA's crc.sv
    // (rtl/crc.sv) and the host-side generators (gen_uart_seq_with_crc.py):
    //   polynomial 0x04C11DB7, init 0xFFFFFFFF, no reflection, no final XOR.
    // The 32-bit value is appended big-endian as the command's last 4 bytes.
    // Catalog anchor: crc of b"123456789" is 0x0376E6E7.
    internal static class Crc32
    {
        // Table-driven form of the same byte-at-a-time LFSR the FPGA runs:
        // c ^= b << 24; 8x (c <<= 1) ^= MSB ? POLY : 0.
        private static readonly uint[] Table = BuildTable();

        private const uint INIT = 0xFFFF_FFFF;
        private const uint POLY = 0x04C1_1DB7;

        private static uint[] BuildTable()
        {
            var table = new uint[256];
            for (int n = 0; n < 256; n++)
            {
                uint c = (uint)n << 24;
                for (int i = 0; i < 8; i++)
                {
                    c = (c & 0x8000_0000) != 0 ? (c << 1) ^ POLY : c << 1;
                }
                table[n] = c;
            }
            return table;
        }

        public static uint Compute(byte[] data)
        {
            uint c = INIT;
            foreach (byte b in data)
            {
                c = (c << 8) ^ Table[(c >> 24) ^ b];
            }
            return c;
        }

        // Returns cmd followed by its 4 big-endian check bytes.
        public static byte[] Append(byte[] cmd)
        {
            uint crc = Compute(cmd);
            var frame = new byte[cmd.Length + 4];
            cmd.CopyTo(frame, 0);
            frame[^4] = (byte)(crc >> 24);
            frame[^3] = (byte)(crc >> 16);
            frame[^2] = (byte)(crc >> 8);
            frame[^1] = (byte)crc;
            return frame;
        }
    }
}
