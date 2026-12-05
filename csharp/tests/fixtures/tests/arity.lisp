;;; Domain and problems of shop3/tests/arity-tests.lisp (Task 20): the DEFDOMAIN taken out
;;; of INIT-DOMAIN, the MAKE-PROBLEMs out of their DEF-FIXTUREs. The problems name no domain;
;;; each case passes :domain, as the upstream FIND-PLANS calls do. ARITY-MISMATCH and
;;; ARITY-MISMATCH-OP signal TASK-ARITY-MISMATCH in SBCL, so they have no oracle case (see
;;; PlannerTests). Left out: the FIND-PLANS-STACK variant (ESS-ARITY-TEST).
(in-package :shop-user)

(defdomain (arity-test-domain :noset t :redefine-ok t)
    (
     (:method (method ?_x ?_y)
       ()
       ((!positive-op)))
     (:method (metamethod . ?args)
       ()
       (method . ?args))
     (:method (metamethodop . ?args)
       ()
       (!has-an-arg . ?args))
     (:operator (!positive-op)
                ()                  ;no preconditions
                ()
                ((prop)))
     (:operator (!negative-op)
                ()                  ;no preconditions
                ((prop))
                ())
     (:operator (!has-an-arg ?_x)
                ()
                ()
                ((prop)))
     (:operator (!add-protect)
                ()
                ()
                ((:protection (prop))))
     (:operator (!remove-protect)
                ()
                ((:protection (prop)))
                ())
     (:operator (!add-neg-protect)
                ()
                ()
                ((:protection (not (prop)))))
     (:operator (!remove-neg-protect)
                ()
                ((:protection (not (prop))))
                ())))

(make-problem 'arity-match
              '() '(method foo bar))

(make-problem 'arity-mismatch
              '() '(method bar))

(make-problem 'arity-match-op
              '() '(!has-an-arg foo))

(make-problem 'arity-mismatch-op
              '() '(!has-an-arg))

(make-problem 'meta
              '() '(metamethod foo bar))

(make-problem 'meta-op
              '() '(metamethodop foo))
