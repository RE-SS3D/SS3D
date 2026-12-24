#ifndef SS3D_VISION_HIDDEN_INCLUDED
#define SS3D_VISION_HIDDEN_INCLUDED

// Below this the field of view's mask counts as hidden: VisionComposite paints it black, so the station shaders and
// the ambient occlusion leave it out.
#define VISION_HIDDEN_BELOW 0.002

#endif
