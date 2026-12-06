// Mod.il - native export stub. ilasm produces the PE (no hand-written machine code).
// The single export _HelloWorld@0 forwards to the compiler-checked C# bootstrap.
.assembly extern mscorlib
{
  .publickeytoken = (B7 7A 5C 56 19 34 E0 89)
  .ver 2:0:0:0
}
.assembly extern Shim
{
  .ver 1:0:0:0
}
.assembly Mod
{
  .hash algorithm 0x00008004
  .ver 1:0:0:0
}
.module Mod.dll
.imagebase 0x62A00000
.file alignment 0x00000200
.stackreserve 0x00100000
.subsystem 0x0003
.corflags 0x00000001

.class public auto ansi beforefieldinit ModEntry extends [mscorlib]System.Object
{
  .method public hidebysig static void HelloWorld() cil managed
  {
    .export [1] as _HelloWorld@0
    .maxstack 8
    call void [Shim]Shim.Entry::Run()
    ret
  }
}
