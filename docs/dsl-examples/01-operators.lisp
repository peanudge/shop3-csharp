;;; 1장. operator — "세상을 바꾸는 가장 작은 동작은 어떻게 적나?"
;;; 실행: scripts/lisp/plan.sh docs/dsl-examples/01-operators.lisp
;;;
;;; 세계: 창고 로봇 r1. 방은 dock, aisle, shelf-a, shelf-b, packing.
;;; 이 장에는 변수도 조건도 없다. operator가 하는 일은 사실 지우기와 더하기뿐이다.
;;; 주의: operator 이름은 domain 안에서 하나뿐이어야 한다. (!move r1 dock aisle)와
;;; (!move r1 aisle shelf-a)를 따로 정의하면 "There is more than one operator named !MOVE"
;;; 오류가 난다. 그래서 이 장은 이름을 나누고, 2장에서 변수로 하나로 합친다.

(in-package :shop-user)

(defdomain warehouse-01
  (
   ;; (:operator 머리 precondition 지울-사실 더할-사실)
   ;; 이 장은 precondition을 비워 둔다: 언제나 실행된다.
   (:operator (!dock-to-aisle)
              ()                        ; precondition: 없음
              ((at r1 dock))            ; 지울 사실
              ((at r1 aisle)))          ; 더할 사실

   (:operator (!aisle-to-shelf-a)
              ()
              ((at r1 aisle))
              ((at r1 shelf-a)))

   (:operator (!pick-up-box1)
              ()
              ((at box1 shelf-a) (hand-empty r1))
              ((holding r1 box1)))))

(defproblem ch01 warehouse-01
  ;; 처음 세상
  ((at r1 dock) (hand-empty r1) (at box1 shelf-a))
  ;; 할 일: operator를 그대로 나열 — 계획은 이 순서 그대로 나온다
  ((!dock-to-aisle)
   (!aisle-to-shelf-a)
   (!pick-up-box1)))
