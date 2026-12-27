namespace TernarySim.Machine;

/// <summary>A device on the port bus. It owns nine ports; the register number is the port minus the base, -4 to 4.</summary>
public interface IPortDevice
{
    /// <summary>Reads a register. Some reads take something out of the device, so call it once per IN instruction.</summary>
    int Read(int register);

    void Write(int register, int value);
}
