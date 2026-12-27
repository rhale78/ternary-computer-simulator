using TernarySim.Server.Protocol;

namespace TernarySim.Server.Tests;

public class FrameBufferTests
{
    [Fact]
    public void Layout_matches_the_protocol_byte_by_byte()
    {
        FrameBuffer frame = new FrameBuffer();
        frame.Begin(1.5);
        frame.BeginBlock(Block.Nets, 0x1234);
        new byte[] { 0, 1, 2 }.CopyTo(frame.Reserve(3));
        Assert.True(frame.EndBlock());
        byte[] expected =
        [
            (byte)'T', (byte)'R', (byte)'N', (byte)'1',
            1, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0xF8, 0x3F,
            3, 0, 0x34, 0x12, 3, 0, 0, 0,
            0, 1, 2, 0, 0, 0, 0, 0,
        ];
        Assert.Equal(expected, frame.End().ToArray());
    }

    [Fact]
    public void Unchanged_blocks_are_left_out()
    {
        FrameBuffer frame = new FrameBuffer();
        Assert.Equal(2, Fill(frame, 7, 8));
        Assert.Equal(0, Fill(frame, 7, 8));
        Assert.Equal(16, frame.Written.Length);
        Assert.Equal(1, Fill(frame, 7, 9));
        Assert.Equal(new byte[] { 9 }, Frame.Parse(frame.Written.ToArray()).Find(Block.Memory, 2));
        frame.Forget(Block.Memory, 1);
        Assert.Equal(1, Fill(frame, 7, 9));
    }

    [Fact]
    public void A_shorter_block_is_a_change()
    {
        FrameBuffer frame = new FrameBuffer();
        foreach (int length in (int[])[5, 3, 0, 4])
        {
            frame.Begin(0);
            frame.BeginBlock(Block.Memory, 1);
            frame.Reserve(length).Clear();
            Assert.True(frame.EndBlock());
        }
    }

    [Fact]
    public void Frames_after_the_first_allocate_nothing()
    {
        FrameBuffer frame = new FrameBuffer();
        StatusBlock status = new StatusBlock();
        for (int i = 0; i < 200; i++)
        {
            Build(frame, status, i);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 200; i < 1200; i++)
        {
            Build(frame, status, i);
        }
        long perFrame = (GC.GetAllocatedBytesForCurrentThread() - before) / 1000;
        Assert.InRange(perFrame, 0, 400);
    }

    private static void Build(FrameBuffer frame, StatusBlock status, int i)
    {
        frame.Begin(i);
        status.Cycles = i;
        frame.AddJson(Block.Status, 0, status, WireJson.Default.StatusBlock);
        frame.BeginBlock(Block.Screen, 0);
        frame.Reserve(8000).Fill((byte)i);
        frame.EndBlock();
        frame.End();
    }

    private static int Fill(FrameBuffer frame, byte first, byte second)
    {
        frame.Begin(0);
        frame.BeginBlock(Block.Memory, 1);
        frame.Reserve(1)[0] = first;
        frame.EndBlock();
        frame.BeginBlock(Block.Memory, 2);
        frame.Reserve(1)[0] = second;
        frame.EndBlock();
        frame.End();
        return frame.BlockCount;
    }
}
