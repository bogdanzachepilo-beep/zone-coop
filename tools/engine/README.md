GAMMA 0.9.5.1 renderer compatibility

Local patch for the existing cooperative X-Ray renderer, included in Zone Coop 0.5.18. Upstream engine authorship and license remain unchanged; see notices/ENGINE-LICENSE.txt and THIRD-PARTY-NOTICES.txt.

The native renderer exposes generic0 for the menu, albedo for non-MSAA final postprocessing, and generic_temp/heat/generic2 for scopes. New shader names are mapped to these existing targets. afterupscaling(bool) preserves the fluent Lua API at native resolution; this renderer has no separate upscaling pass. MSAA keeps its native postprocess blender.

Verified in an isolated native client with a live world and visible main menu/settings after GAMMA 0.9.5.1 migration.
