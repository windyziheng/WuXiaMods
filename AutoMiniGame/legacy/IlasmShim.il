// IlasmShim.il - minimal native-export managed DLL prototype.
// Tests whether ilasm can produce a DLL whose _HelloWorld@0 export the game can call.
.assembly extern mscorlib
{
  .publickeytoken = (B7 7A 5C 56 19 34 E0 89)
  .ver 2:0:0:0
}
.assembly IlasmShim
{
  .hash algorithm 0x00008004
  .ver 1:0:0:0
}
.module IlasmShim.dll
.imagebase 0x62A00000
.file alignment 0x00000200
.stackreserve 0x00100000
.subsystem 0x0003
.corflags 0x00000001

.class public auto ansi beforefieldinit Shim extends [mscorlib]System.Object
{
  .method public hidebysig static void HelloWorld() cil managed
  {
    .export [1] as _HelloWorld@0
    .maxstack 8
    .try
    {
      ldstr "H:\\SteamLibrary\\steamapps\\common\\Tale of Wuxia\\Mods\\AutoMiniGame\\logs\\ilasm-probe.txt"
      ldstr "ilasm native export OK"
      call void [mscorlib]System.IO.File::WriteAllText(string, string)
      leave.s DONE
    }
    catch [mscorlib]System.Exception
    {
      pop
      leave.s DONE
    }
    DONE:
    ret
  }
}

