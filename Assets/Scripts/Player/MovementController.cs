using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public class MovementController : MonoBehaviour
{
    [SerializeField] private float speed = 5f;
    [SerializeField] private float rotationSpeed = 10f;
    [Tooltip("Speed multiplier while sprinting (hold Left Shift).")]
    [SerializeField] private float sprintMultiplier = 2f;
    private float speedMultiplier = 1f;

    private Rigidbody rb;
    private Animator anim;

    [Tooltip("The camera movement should be relative to. Assign your gameplay camera here. Falls back to Camera.main if left empty.")]
    [SerializeField] private Camera cam;

    // Stacks from the Efficiency buff.
    public void ApplySpeedMultiplier(float mult)
    {
        speedMultiplier *= mult;
    }

    // The camera movement is currently relative to (resolves lazily if unset).
    public Camera CurrentCamera
    {
        get
        {
            if (cam == null) cam = Camera.main;
            return cam;
        }
    }

    // Called by camera switching logic (e.g. CameraTrigger) when the active camera changes.
    public void SetCamera(Camera newCam)
    {
        cam = newCam;
    }

    private Vector3 input;
    private bool isSprinting;
    private bool hasSprintingParam;
    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        // Collisions should never spin the character; facing is controlled by
        // MoveRotation below. This also stops corner hits from adding a twist.
        rb.maxAngularVelocity = 0f;

        // Animator is allowed to live on this object or on a child (e.g. the
        // animated character model nested under the physics player object).
        anim = GetComponentInChildren<Animator>();

        if (speed <= 0f)
        {
            Debug.LogWarning("MovementController: Speed is " + speed + " - the player will rotate but never move. Set Speed on the MovementController component in the Inspector.", this);
        }

        // Warn about the two most common animation setup mistakes.
        if (anim == null)
        {
            Debug.LogError("MovementController: No Animator found on this object or any of its children - walking animations won't play. Make sure the animated character model is a child of the player.", this);
        }
        else if (anim.runtimeAnimatorController == null)
        {
            Debug.LogError("MovementController: The Animator has no Controller assigned. Drag your Animator Controller into the Animator's 'Controller' field.", this);
        }
        else
        {
            // Cache which parameters exist so we never push values the
            // controller doesn't have (SetBool on a missing parameter spams
            // warnings every frame).
            bool hasIsMoving = false;
            foreach (AnimatorControllerParameter param in anim.parameters)
            {
                if (param.name == "isMoving")
                {
                    if (param.type != AnimatorControllerParameterType.Bool)
                    {
                        Debug.LogError("MovementController: The 'isMoving' parameter is a " + param.type + " but the code sets it as a Bool. In the Animator window, recreate it as a Bool parameter.", this);
                    }
                    else
                    {
                        hasIsMoving = true;
                    }
                }
                else if (param.name == "isSprinting")
                {
                    if (param.type == AnimatorControllerParameterType.Bool)
                    {
                        hasSprintingParam = true;
                    }
                    else
                    {
                        Debug.LogError("MovementController: The 'isSprinting' parameter is a " + param.type + " but the code sets it as a Bool. In the Animator window, recreate it as a Bool parameter.", this);
                    }
                }
            }

            if (!hasIsMoving)
            {
                Debug.LogError("MovementController: The Animator Controller has no parameter named 'isMoving'. Open the Animator window, create a Bool parameter named exactly 'isMoving', and use it as the condition on your Idle->Walk transitions.", this);
            }
            if (!hasSprintingParam)
            {
                Debug.LogWarning("MovementController: No Bool parameter 'isSprinting' - sprinting still changes speed, but the Animator can't switch to a run animation. Re-run the dog retarget tool, or add the parameter by hand.", this);
            }
        }

        // Warn if the character can tip over while idle.
        if ((rb.constraints & RigidbodyConstraints.FreezeRotationX) == 0 ||
            (rb.constraints & RigidbodyConstraints.FreezeRotationZ) == 0)
        {
            Debug.LogWarning("MovementController: Rigidbody rotation is not frozen on X/Z - the character will tip over and roll when idle. On the player's Rigidbody: Constraints -> Freeze Rotation X and Z.", this);
        }
    }
    private void Update()
    {
        if (GameSession.Ended)
        {
            input = Vector3.zero;
            isSprinting = false;
            if (anim != null) UpdateAnimations();
            return;
        }

        GetInput();
        UpdateAnimations();
    }
    private void UpdateAnimations()
    {
        bool moving = input != Vector3.zero;
        anim.SetBool("isMoving", moving);
        if (hasSprintingParam)
        {
            anim.SetBool("isSprinting", isSprinting);
        }
    }
    private void GetInput()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        input.z = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        input.x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        isSprinting = kb.leftShiftKey.isPressed;
    }
    private void FixedUpdate()
    {
        if (GameSession.Ended) return;

        // Collisions with wall/counter corners can add Y angular velocity to a
        // non-kinematic Rigidbody. MoveRotation then fights that spin, which
        // makes the dog whip around when running into a corner. Clear it every
        // physics step so only this script controls facing.
        rb.angularVelocity = Vector3.zero;

        Vector3 moveDirection = CameraRelativeInput(input);
        if (moveDirection.sqrMagnitude > 0.01f)
        {
            rb.MovePosition(transform.position + moveDirection * speed * speedMultiplier * (isSprinting ? sprintMultiplier : 1f) * Time.fixedDeltaTime);
            RotateTowards(moveDirection);
        }
    }
    private Vector3 CameraRelativeInput(Vector3 rawInput)
    {
        // Camera.main can be null during Awake (camera added later, disabled at
        // start, scene load order). Re-resolve it instead of throwing.
        if (cam == null)
        {
            cam = Camera.main;
            if (cam == null)
            {
                // No MainCamera available yet - use world-relative input so movement still works.
                return rawInput.normalized;
            }
        }
        Vector3 camForward = cam.transform.forward;
        Vector3 camRight = cam.transform.right;
        camForward.y = 0f;
        camRight.y = 0f;
        camForward.Normalize();
        camRight.Normalize();
        return (camForward * rawInput.z + camRight * rawInput.x).normalized;
    }
    private void RotateTowards(Vector3 direction)
    {
        Quaternion targetRotation = Quaternion.LookRotation(direction);
        // Start from the physics rotation, not the interpolated Transform one,
        // so camera switches/collision corrections cannot add an extra twist.
        rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRotation,
            Mathf.Clamp01(rotationSpeed * Time.fixedDeltaTime)));
    }
}
