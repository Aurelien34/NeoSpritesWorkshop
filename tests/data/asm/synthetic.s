	global synthFixPalettes_start, synthFixPalettes_end 
	global synthFixMap_start, synthFixMap_end 
	global synthSpritePalettes_start, synthSpritePalettes_end 
	global synthSprites_scb1_header_start, synthSprites_scb1_header_end 
	global synthSprite_scb1_ship_start, synthSprite_scb1_ship_end 
	global synthSprite_scb1_1_start, synthSprite_scb1_1_end 
	global synthSprites_scb1_footer_start, synthSprites_scb1_footer_end 
	global synthSprites_scb2_header_start, synthSprites_scb2_header_end 
	global synthSprite_scb2_ship_start, synthSprite_scb2_ship_end 
	global synthSprite_scb2_1_start, synthSprite_scb2_1_end 
	global synthSprites_scb2_footer_start, synthSprites_scb2_footer_end 
	global synthSprites_scb3_header_start, synthSprites_scb3_header_end 
	global synthSprite_scb3_ship_start, synthSprite_scb3_ship_end 
	global synthSprite_scb3_1_start, synthSprite_scb3_1_end 
	global synthSprites_scb3_footer_start, synthSprites_scb3_footer_end 
	global synthSprites_scb4_header_start, synthSprites_scb4_header_end 
	global synthSprite_scb4_ship_start, synthSprite_scb4_ship_end 
	global synthSprite_scb4_1_start, synthSprite_scb4_1_end 
	global synthSprites_scb4_footer_start, synthSprites_scb4_footer_end 

	section text

; Fix layer palette data, 16x16 colors palettes. See https://wiki.neogeodev.org/index.php?title=Colors
synthFixPalettes_start:
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $8000, $7fff, $0f00, $00f0, $000f, $4210, $1234, $abcd, $0001, $0002, $0003, $0004, $0005, $0006, $0007, $0008
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
	dc.w $0000, $0111, $0222, $0333, $0444, $0555, $0666, $0777, $0888, $0999, $0aaa, $0bbb, $0ccc, $0ddd, $0eee, $0fff
synthFixPalettes_end:

; Fix map data 40 columns, 2 used tiles. The first word of each line is the row number. Set VRAM_MOD ($3C0004) register to 32 when transfering to VRAM
synthFixMap_start:
	dc.w $0005, $0020, $0020, $0020, $2041, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020
	dc.w $001f, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $0020, $f0ff
synthFixMap_end:

; Sprite palette data, 3x16 colors unique palettes. See https://wiki.neogeodev.org/index.php?title=Colors
synthSpritePalettes_start:
	dc.w $8000, $7fff, $0f00, $00f0, $000f, $4210, $1234, $abcd, $0001, $0002, $0003, $0004, $0005, $0006, $0007, $0008
	dc.w $0000, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111, $1111
	dc.w $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222, $2222
synthSpritePalettes_end:

; Sprite tilemaps (VRAM $0000 to $6FFF). Header data contains object count and sprite count. Each sprite starts with the word length of the given sprite data in order to avoid 64 words padding
synthSprites_scb1_header_start:
	dc.w $0002, $0003
synthSprites_scb1_header_end:

; Sprite ship, 2 vertical tiles, 1 sticky sprites
synthSprite_scb1_ship_start:
	dc.w $0004, $2345, $1011, $0010, $1106, $0004, $bcde, $12a8, $0011, $1000
synthSprite_scb1_ship_end:

; Sprite 1, 1 vertical tiles, 0 sticky sprites
synthSprite_scb1_1_start:
	dc.w $0002, $00ff, $1100
synthSprite_scb1_1_end:

; End of tilemaps
synthSprites_scb1_footer_start:
synthSprites_scb1_footer_end:

; Sprite shrinking coefficients (VRAM $8000 to $81FF)
synthSprites_scb2_header_start:
synthSprites_scb2_header_end:

; Sprite ship, 1 sticky sprites
synthSprite_scb2_ship_start:
	dc.w $0fc8, $0ec8
synthSprite_scb2_ship_end:

; Sprite 1, 0 sticky sprites
synthSprite_scb2_1_start:
	dc.w $0fff
synthSprite_scb2_1_end:

; End of shrinking coefficients
synthSprites_scb2_footer_start:
synthSprites_scb2_footer_end:

; Sprite vertical positions (VRAM $8200 to $83FF)
synthSprites_scb3_header_start:
synthSprites_scb3_header_end:

; Sprite ship, 1 sticky sprites
synthSprite_scb3_ship_start:
	dc.w $f002, $0042
synthSprite_scb3_ship_end:

; Sprite 1, 0 sticky sprites
synthSprite_scb3_1_start:
	dc.w $fc01
synthSprite_scb3_1_end:

; End of vertical positions
synthSprites_scb3_footer_start:
synthSprites_scb3_footer_end:

; Sprite horizontal positions (VRAM $8400 to $85FF)
synthSprites_scb4_header_start:
synthSprites_scb4_header_end:

; Sprite ship, 1 sticky sprites
synthSprite_scb4_ship_start:
	dc.w $6000, $0000
synthSprite_scb4_ship_end:

; Sprite 1, 0 sticky sprites
synthSprite_scb4_1_start:
	dc.w $fe80
synthSprite_scb4_1_end:

; End of horizontal positions
synthSprites_scb4_footer_start:
synthSprites_scb4_footer_end:

