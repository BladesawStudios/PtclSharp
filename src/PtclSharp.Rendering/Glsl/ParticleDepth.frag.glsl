#version 450 core

in vec2 uv;
layout(location = 0) out float scaled;

uniform sampler2D linearDepth;   // the scene's view-space distance, as texel * distanceScale + distanceOffset world units
uniform float distanceScale;
uniform float distanceOffset;
uniform float offset;            // what the program adds to the texel times scale to get the distance back
uniform float scale;

// The particle shaders compute the scene distance as texel * scale + offset, so the texture holds the inverse of that.
void main()
{
    scaled = (texture(linearDepth, uv).r * distanceScale + distanceOffset - offset) / scale;
}
