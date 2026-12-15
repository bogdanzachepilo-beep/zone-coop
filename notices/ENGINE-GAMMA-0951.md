The native engine and its underlying components retain their original authorship
and the license supplied in ENGINE-LICENSE.txt.

Zone Coop 0.5.17 changes the level-name option exposed to shader scripts so that
SSS 24 can compile menu shaders before the game level exists. The cooperative
engine is retained; single-player executables are not substituted.

Applied to `src/Layers/xrRenderDX10/dx10ResourceManager_Scripting.cpp`:

```diff
 LPCSTR _get_level()
 {
+    // Menu shaders can query level options before a world exists (SSS 24).
+    if (!g_pGameLevel)
+        return "";
     const shared_str level_name = g_pGameLevel->name();
     return level_name.c_str();
 }
```

This note describes only the local compatibility change. The rendering engine,
SSS, Anomaly, GAMMA and cooperative foundation are not authored by Zone Coop.
