	global back_eyecatcher_mslugFixPalettes_start, back_eyecatcher_mslugFixPalettes_end 
	global back_eyecatcher_mslugFixMap_start, back_eyecatcher_mslugFixMap_end 
	global back_eyecatcher_mslugSpritePalettes_start, back_eyecatcher_mslugSpritePalettes_end 
	global back_eyecatcher_mslugSprites_scb1_header_start, back_eyecatcher_mslugSprites_scb1_header_end 
	global back_eyecatcher_mslugSprites_scb1_footer_start, back_eyecatcher_mslugSprites_scb1_footer_end 
	global back_eyecatcher_mslugSprites_scb2_header_start, back_eyecatcher_mslugSprites_scb2_header_end 
	global back_eyecatcher_mslugSprites_scb2_footer_start, back_eyecatcher_mslugSprites_scb2_footer_end 
	global back_eyecatcher_mslugSprites_scb3_header_start, back_eyecatcher_mslugSprites_scb3_header_end 
	global back_eyecatcher_mslugSprites_scb3_footer_start, back_eyecatcher_mslugSprites_scb3_footer_end 
	global back_eyecatcher_mslugSprites_scb4_header_start, back_eyecatcher_mslugSprites_scb4_header_end 
	global back_eyecatcher_mslugSprites_scb4_footer_start, back_eyecatcher_mslugSprites_scb4_footer_end 

	section text

; Fix layer palette data, 16x16 colors palettes. See https://wiki.neogeodev.org/index.php?title=Colors
back_eyecatcher_mslugFixPalettes_start:
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
	dc.w $0000, $000a, $0a00, $0a0a, $00a0, $0aa0, $00aa, $0aaa, $f555, $f55f, $ff55, $ff5f, $f5f5, $fff5, $f5ff, $ffff
back_eyecatcher_mslugFixPalettes_end:

; Fix map data 40 columns, 0 used tiles. The first word of each line is the row number. Set VRAM_MOD ($3C0004) register to 32 when transfering to VRAM
back_eyecatcher_mslugFixMap_start:
back_eyecatcher_mslugFixMap_end:

; Sprite palette data, 0x16 colors unique palettes. See https://wiki.neogeodev.org/index.php?title=Colors
back_eyecatcher_mslugSpritePalettes_start:
back_eyecatcher_mslugSpritePalettes_end:

; Sprite tilemaps (VRAM $0000 to $6FFF). Header data contains object count and sprite count. Each sprite starts with the word length of the given sprite data in order to avoid 64 words padding
back_eyecatcher_mslugSprites_scb1_header_start:
	dc.w $0000, $0000
back_eyecatcher_mslugSprites_scb1_header_end:

; End of tilemaps
back_eyecatcher_mslugSprites_scb1_footer_start:
back_eyecatcher_mslugSprites_scb1_footer_end:

; Sprite shrinking coefficients (VRAM $8000 to $81FF)
back_eyecatcher_mslugSprites_scb2_header_start:
back_eyecatcher_mslugSprites_scb2_header_end:

; End of shrinking coefficients
back_eyecatcher_mslugSprites_scb2_footer_start:
back_eyecatcher_mslugSprites_scb2_footer_end:

; Sprite vertical positions (VRAM $8200 to $83FF)
back_eyecatcher_mslugSprites_scb3_header_start:
back_eyecatcher_mslugSprites_scb3_header_end:

; End of vertical positions
back_eyecatcher_mslugSprites_scb3_footer_start:
back_eyecatcher_mslugSprites_scb3_footer_end:

; Sprite horizontal positions (VRAM $8400 to $85FF)
back_eyecatcher_mslugSprites_scb4_header_start:
back_eyecatcher_mslugSprites_scb4_header_end:

; End of horizontal positions
back_eyecatcher_mslugSprites_scb4_footer_start:
back_eyecatcher_mslugSprites_scb4_footer_end:

