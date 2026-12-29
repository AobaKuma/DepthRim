# The turbine's parts without an outline, for turbine_wrecks.py: ART/Parts/<view>_base.png and <view>_machine.png.
# Run after krita_current_turbine.py. blades: the ones that did not break off.
PARTS = 'south'; end_on('', True, blades=(0, 2, 5, 6))
PARTS = 'north'; end_on('', False, blades=(1, 4, 7))
PARTS = 'east'; broadside('', 1)
