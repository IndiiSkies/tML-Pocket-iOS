using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using MonoMod.Core.Platforms;

namespace MobileLauncher.Ios;

/// <summary>
/// Page-backed executable memory allocator for iOS ARM64 JIT.
/// Delegates raw page allocation to signed native helpers in libmain.dylib so
/// MonoMod never drops unsigned Mach-O helper dylibs into /tmp.
/// </summary>
internal sealed class IosMemoryAllocator : IMemoryAllocator
{
    private const int DefaultPageSize = 16 * 1024;
    private readonly object _sync = new();
    private readonly List<Slab> _execSlabs = new();
    private readonly List<Slab> _dataSlabs = new();

    public int MaxSize => 1024 * 1024;

    public bool TryAllocate(AllocationRequest request, [MaybeNullWhen(false)] out IAllocatedMemory allocated)
    {
        return TryAllocateCore(request, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out allocated);
    }

    public bool TryAllocateInRange(PositionedAllocationRequest request, [MaybeNullWhen(false)] out IAllocatedMemory allocated)
    {
        if (TryAllocateCore(request.Base, request.Target, request.LowBound, request.HighBound, out allocated))
        {
            return true;
        }

        allocated = null;
        return false;
    }

    private bool TryAllocateCore(
        AllocationRequest request,
        IntPtr target,
        IntPtr lowBound,
        IntPtr highBound,
        [MaybeNullWhen(false)] out IAllocatedMemory allocated)
    {
        int size = Math.Max(1, request.Size);
        int alignment = Math.Max(4, request.Alignment);
        bool executable = request.Executable;
        bool ranged = lowBound != IntPtr.Zero || highBound != IntPtr.Zero;

        lock (_sync)
        {
            var slabs = executable ? _execSlabs : _dataSlabs;
            foreach (var slab in slabs)
            {
                if (slab.TrySlice(size, alignment, ranged, lowBound, highBound, out var slice))
                {
                    allocated = slice;
                    return true;
                }
            }

            int slabSize = AlignUp(Math.Max(size + alignment, DefaultPageSize * 4), DefaultPageSize);
            IntPtr baseAddr = ranged
                ? NativeIosMonoMod.AllocInRange((nuint)slabSize, executable ? 1 : 0, target, lowBound, highBound)
                : NativeIosMonoMod.Alloc((nuint)slabSize, executable ? 1 : 0);

            if (baseAddr == IntPtr.Zero)
            {
                allocated = null;
                return false;
            }

            if (ranged && !IsInRange(baseAddr, size, lowBound, highBound))
            {
                NativeIosMonoMod.Free(baseAddr, (nuint)slabSize);
                allocated = null;
                return false;
            }

            var newSlab = new Slab(baseAddr, slabSize, executable);
            slabs.Add(newSlab);
            if (newSlab.TrySlice(size, alignment, ranged, lowBound, highBound, out var newSlice))
            {
                allocated = newSlice;
                return true;
            }

            allocated = null;
            return false;
        }
    }

    private static bool IsInRange(IntPtr address, int size, IntPtr lowBound, IntPtr highBound)
    {
        ulong addr = (ulong)address.ToInt64();
        ulong end = addr + (ulong)size;
        ulong low = (ulong)lowBound.ToInt64();
        ulong high = (ulong)highBound.ToInt64();
        return addr >= low && end <= high;
    }

    private static int AlignUp(int value, int alignment)
    {
        int mask = alignment - 1;
        return (value + mask) & ~mask;
    }

    private sealed class Slab(IntPtr baseAddress, int capacity, bool executable)
    {
        private int _offset;

        public bool TrySlice(
            int size,
            int alignment,
            bool ranged,
            IntPtr lowBound,
            IntPtr highBound,
            [MaybeNullWhen(false)] out IAllocatedMemory slice)
        {
            int aligned = AlignUp(_offset, alignment);
            if (aligned + size > capacity)
            {
                slice = null;
                return false;
            }

            IntPtr ptr = IntPtr.Add(baseAddress, aligned);
            if (ranged && !IsInRange(ptr, size, lowBound, highBound))
            {
                slice = null;
                return false;
            }

            _offset = aligned + size;
            slice = new AllocatedSlice(ptr, size, executable);
            return true;
        }
    }

    private sealed class AllocatedSlice(IntPtr baseAddress, int size, bool isExecutable) : IAllocatedMemory
    {
        public bool IsExecutable => isExecutable;
        public IntPtr BaseAddress => baseAddress;
        public int Size => size;

        public unsafe Span<byte> Memory => new((void*)baseAddress, size);

        public void Dispose()
        {
            // Slabs stay live for the process lifetime so MonoMod trampolines are never dangling.
        }
    }
}
