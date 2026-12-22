using System;
using System.Collections.Generic;
using CoreBoy.cpu.op;
using CoreBoy.gpu;

namespace CoreBoy.cpu.op
{
    public abstract class Op
    {
        public virtual bool ReadsMemory() => false;
        public virtual bool WritesMemory() => false;
        public virtual int OperandLength() => 0;
        public virtual int Execute(Registers registers, IAddressSpace addressSpace, int[] args, int context) => context;
        public virtual void SwitchInterrupts(InterruptManager interruptManager)
        {
        }

        public virtual bool Proceed(Registers registers) => true;
        public virtual bool ForceFinishCycle() => false;
        public virtual SpriteBug.CorruptionType? CausesOemBug(Registers registers, int context) => null;

        // Cached flags let the interpreter avoid several virtual calls per operation.
        public bool ReadsMemoryFlag;
        public bool WritesMemoryFlag;
        public bool HasSwitchInterrupts;
        public bool AlwaysProceeds = true;
        public bool ForceFinishFlag;
        public bool MayCauseOemBug;

        protected static bool InOamArea(int address) => address >= 0xfe00 && address <= 0xfeff;
    }
}
