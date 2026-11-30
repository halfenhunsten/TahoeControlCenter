import ctypes
import ctypes.wintypes as wt
import os
import sys

D3DCOMPILE_OPTIMIZATION_LEVEL3 = (1 << 15)

d3dcompiler = ctypes.WinDLL(r"C:\Windows\System32\d3dcompiler_47.dll")

class ID3DBlobVtbl(ctypes.Structure):
    _fields_ = [
        ("QueryInterface", ctypes.c_void_p),
        ("AddRef", ctypes.c_void_p),
        ("Release", ctypes.CFUNCTYPE(wt.ULONG, ctypes.c_void_p)),
        ("GetBufferPointer", ctypes.CFUNCTYPE(ctypes.c_void_p, ctypes.c_void_p)),
        ("GetBufferSize", ctypes.CFUNCTYPE(ctypes.c_size_t, ctypes.c_void_p)),
    ]

class ID3DBlob(ctypes.Structure):
    _fields_ = [("lpVtbl", ctypes.POINTER(ID3DBlobVtbl))]

d3dcompiler.D3DCompile.restype = ctypes.c_long
d3dcompiler.D3DCompile.argtypes = [
    ctypes.c_char_p, ctypes.c_size_t, ctypes.c_char_p,
    ctypes.c_void_p, ctypes.c_void_p, ctypes.c_char_p, ctypes.c_char_p,
    wt.UINT, wt.UINT,
    ctypes.POINTER(ctypes.POINTER(ID3DBlob)), ctypes.POINTER(ctypes.POINTER(ID3DBlob))
]

base_dir = os.path.dirname(os.path.abspath(__file__))
hlsl_path = os.path.join(base_dir, "Shaders", "LiquidGlass.hlsl")
ps_path = os.path.join(base_dir, "Shaders", "LiquidGlass.ps")

with open(hlsl_path, "rb") as f:
    src = f.read()

code_blob = ctypes.POINTER(ID3DBlob)()
err_blob = ctypes.POINTER(ID3DBlob)()

hr = d3dcompiler.D3DCompile(
    src, len(src), hlsl_path.encode("utf-8"),
    None, None, b"main", b"ps_3_0",
    D3DCOMPILE_OPTIMIZATION_LEVEL3, 0,
    ctypes.byref(code_blob), ctypes.byref(err_blob)
)

if err_blob:
    vt = err_blob.contents.lpVtbl.contents
    ptr = vt.GetBufferPointer(err_blob)
    sz = vt.GetBufferSize(err_blob)
    msg = ctypes.string_at(ptr, sz).decode("utf-8", errors="replace")
    vt.Release(err_blob)
    print("Compiler output:", msg)

if hr != 0:
    print(f"D3DCompile failed: 0x{hr & 0xffffffff:08x}")
    sys.exit(1)

vt = code_blob.contents.lpVtbl.contents
ptr = vt.GetBufferPointer(code_blob)
sz = vt.GetBufferSize(code_blob)
bytecode = ctypes.string_at(ptr, sz)
vt.Release(code_blob)

with open(ps_path, "wb") as f:
    f.write(bytecode)

print(f"Compiled {ps_path} ({len(bytecode)} bytes)")
