# UI template source

The v5 editor and Python render pipeline use a v4.1-compatible configuration schema. Runtime component PNGs, fonts, audio and user video are local-only external inputs. Restore them at 01_raw_sources/ and 02_components_clean/ before offline use; the website deployment bundle is separately retained locally. The template is usable but is not a fully verified replica of the official game UI. Run `node 04_templates/test_v5_protocol.mjs` for the protocol contracts.
