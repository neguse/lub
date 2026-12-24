/* The functions of TinyC# Math that no machine has as one instruction. The C
   here and TcsMath in src/tcs-system/dotnet are the same algorithms and give
   the same bits. The trigonometric functions come from CORE-MATH and are
   correctly rounded; exp, log and pow come from musl, which has them from Arm.

   They count on IEEE 754 binary32 and binary64, rounded to nearest, and must
   not change with the optimizer: FLT_EVAL_METHOD == 0, no fast-math, and no
   fused multiply-add (-ffp-contract=off). */
#ifndef TCS_MATH_H
#define TCS_MATH_H

float tcs_sinf(float x);
float tcs_cosf(float x);
float tcs_tanf(float x);
float tcs_atan2f(float y, float x);
float tcs_expf(float x);
float tcs_logf(float x);
float tcs_powf(float x, float y);

#endif
